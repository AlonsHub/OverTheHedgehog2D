using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

//scripted playtests for level design: plays a level in play mode with exact throws (angle, pull, when to
//split a cluster) and writes what each throw popped to a JSON-lines file, one line per sequence.
//it only drives the real game objects (Thrower, Grabber, ClusterHog), so the physics and rules are the game's own.
//the player's saved progress is put back afterwards, so a playtest never unlocks levels or sets records
public static class LevelPlaytest
{
    [Serializable]
    public class Shot
    {
        [Tooltip("Launch direction in degrees, 0 = straight right, 90 = straight up")]
        public float angle;
        [Tooltip("Pull distance, clamped to the Thrower's limits")]
        public float pull;
        [Tooltip("Seconds after launch to split a cluster hog; negative = never tap")]
        public float split = -1f;
    }

    [Serializable]
    public class Sequence
    {
        [Tooltip("Level index for this sequence; negative = the plan's level")]
        public int level = -1;
        public List<Shot> shots = new List<Shot>();
    }

    [Serializable]
    public class Plan
    {
        public int level;
        public float timeScale = 1f;
        [Tooltip("Game seconds per rendered frame (Time.captureDeltaTime): one physics step per frame makes runs repeatable and as fast as the editor can draw")]
        public float frameStep = 0.02f;
        public List<Sequence> sequences = new List<Sequence>();
    }

    [Serializable]
    class ShotResult
    {
        public string hog;
        public Vector2 impact;
        public bool split;
        public int alive;
        public List<string> popped = new List<string>();
        public int bossHp;
    }

    [Serializable]
    class SequenceResult
    {
        public int level;
        public int sequence;
        public int hensStart;
        public List<Shot> shots;
        public List<ShotResult> results = new List<ShotResult>();
        public bool won;
        public bool over;
        public int score;
        //a sequence with no shots is a spawn check: how far each piece of the level moved on its own
        public List<string> drift = new List<string>();
    }

    //how long a shot may take to play out before we stop waiting, in game seconds
    const float ShotTimeout = 12f;
    //nothing may move faster than this for SettleHold seconds for the garden to count as still
    const float StillSpeed = 0.08f;
    const float SettleHold = 0.6f;
    //an exploding hog sits on its fuse for about a second after landing: never call it settled before this
    const float MinShotTime = 2.2f;
    const float LoadTimeout = 15f;
    //a spawn check watches the untouched level this long, in game seconds
    const float SpawnWatch = 3f;


    enum Stage { Loading, Aiming, Flying, Settling, Watching }

    static Plan _plan;
    static string _outPath;
    static int _seq;
    static int _shot;
    static Stage _stage;
    static float _stageStart;
    static float _stillSince;
    static float _launchTime;
    static Hog _thrown;
    static bool _splitDone;
    static bool _impactLogged;
    static SequenceResult _current;
    //hens standing before the shot, by name: a popped hen is destroyed before the shot is scored
    static Dictionary<Enemy, string> _aliveBefore;
    static Dictionary<Transform, (string name, Vector3 position)> _spawnPositions;
    //the scene being replaced: LoadScene swaps scenes a frame later, so its objects must not be mistaken for the new level's
    static GameManager _staleManager;
    static Dictionary<string, int> _savedInts;
    static float _savedTimeScale;
    static float _savedCaptureDelta;

    public static bool Running => _plan != null;

    static readonly Queue<(string plan, string output)> _queue = new Queue<(string, string)>();

    //runs dir/name.plan.json into dir/name.jsonl for each name, one after the other. every plan is checked and
    //every output emptied before the first one starts, so a bad plan never leaves stale results or a stuck queue
    public static void RunQueue(string dir, params string[] names)
    {
        if (Running || _queue.Count > 0)
            throw new InvalidOperationException("LevelPlaytest: a playtest is already running");
        if (names.Length == 0)
            throw new ArgumentException("LevelPlaytest: no plans to run");
        var entries = new List<(string, string)>();
        foreach (var name in names)
        {
            var planPath = Path.Combine(dir, name + ".plan.json");
            if (!File.Exists(planPath)) throw new FileNotFoundException($"LevelPlaytest: no plan at {planPath}");
            var planJson = File.ReadAllText(planPath);
            Validate(planJson);
            entries.Add((planJson, Path.Combine(dir, name + ".jsonl")));
        }
        foreach (var (_, output) in entries) File.WriteAllText(output, "");
        foreach (var entry in entries) _queue.Enqueue(entry);
        RunNext();
    }

    static void RunNext()
    {
        var (planJson, output) = _queue.Dequeue();
        try
        {
            Run(planJson, output);
        }
        catch (Exception e)
        {
            _queue.Clear();
            File.AppendAllText(output, "{\"error\":" + JsonString(e.Message) + "}\n");
            throw;
        }
    }

    //plan is a JSON Plan; results go to outPath (overwritten), one JSON object per line, then a final {"done":true}
    public static void Run(string planJson, string outPath)
    {
        if (Running)
            throw new InvalidOperationException("LevelPlaytest: a playtest is already running");
        var plan = Validate(planJson);
        var catalogue = LevelCatalogue.Load();

        _plan = plan;
        _outPath = outPath;
        File.WriteAllText(outPath, "");
        SaveProgress(catalogue.Count);
        _savedTimeScale = Time.timeScale;
        _savedCaptureDelta = Time.captureDeltaTime;
        Time.captureDeltaTime = plan.frameStep;
        _seq = 0;
        StartSequence();
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    static Plan Validate(string planJson)
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("LevelPlaytest: enter play mode first");
        var plan = JsonUtility.FromJson<Plan>(planJson);
        if (plan == null || plan.sequences.Count == 0)
            throw new ArgumentException("LevelPlaytest: the plan has no sequences");
        var catalogue = LevelCatalogue.Load();
        foreach (var sequence in plan.sequences)
        {
            var level = sequence.level < 0 ? plan.level : sequence.level;
            if (catalogue == null || level < 0 || level >= catalogue.Count)
                throw new ArgumentException($"LevelPlaytest: no level {level} in the catalogue");
        }
        if (plan.timeScale <= 0f || plan.timeScale > 10f)
            throw new ArgumentException($"LevelPlaytest: timeScale {plan.timeScale} must be in (0, 10]");
        if (plan.frameStep <= 0f || plan.frameStep > 0.1f)
            throw new ArgumentException($"LevelPlaytest: frameStep {plan.frameStep} must be in (0, 0.1]");
        return plan;
    }

    public static void Abort()
    {
        _queue.Clear();
        if (!Running) return;
        Append("{\"aborted\":true}");
        Finish();
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) Abort();
    }

    static void StartSequence()
    {
        var sequence = _plan.sequences[_seq];
        _current = new SequenceResult { level = sequence.level < 0 ? _plan.level : sequence.level, sequence = _seq, shots = sequence.shots };
        _shot = 0;
        _staleManager = GameManager.Instance;
        Time.timeScale = _plan.timeScale;
        LevelProgress.Play(_current.level);
        Enter(Stage.Loading);
    }

    static void Enter(Stage stage)
    {
        _stage = stage;
        _stageStart = Time.time;
        _stillSince = -1f;
    }

    static void Tick()
    {
        try
        {
            Step();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Append("{\"error\":" + JsonString(e.Message) + "}");
            Finish();
        }
    }

    static void Step()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
        var gm = GameManager.Instance;
        var thrower = UnityEngine.Object.FindFirstObjectByType<Thrower>();
        var grabber = UnityEngine.Object.FindFirstObjectByType<Grabber>();

        switch (_stage)
        {
            case Stage.Loading:
                if (gm == null || gm == _staleManager || thrower == null || grabber == null || gm.LevelIndex != _current.level)
                {
                    if (Time.time - _stageStart > LoadTimeout) throw new TimeoutException("level did not load");
                    return;
                }
                if (_current.shots.Count == 0)
                {
                    _current.hensStart = Enemy.AliveCount;
                    _spawnPositions = new Dictionary<Transform, (string, Vector3)>();
                    foreach (var piece in LevelPieces(gm)) _spawnPositions[piece] = (piece.name, piece.position);
                    Enter(Stage.Watching);
                    return;
                }
                if (!thrower.IsLoaded || grabber.locked) return;
                if (_current.hensStart == 0) _current.hensStart = Enemy.AliveCount;
                Enter(Stage.Aiming);
                return;

            case Stage.Watching:
                if (Time.time - _stageStart < SpawnWatch) return;
                foreach (var pair in _spawnPositions)
                {
                    if (pair.Key == null) { _current.drift.Add($"{pair.Value.name} gone"); continue; }
                    var d = pair.Key.position - pair.Value.position;
                    _current.drift.Add($"{pair.Key.name} dx {d.x:+0.000;-0.000} dy {d.y:+0.000;-0.000} rot {pair.Key.eulerAngles.z:0.0}");
                }
                EndSequence(gm);
                return;

            case Stage.Aiming:
                if (!thrower.IsLoaded || grabber.locked)
                {
                    if (Time.time - _stageStart > LoadTimeout) throw new TimeoutException("next hog never loaded");
                    return;
                }
                FireShot(thrower, grabber, _current.shots[_shot]);
                return;

            case Stage.Flying:
            case Stage.Settling:
                WatchShot(gm, thrower);
                return;
        }
    }

    static void FireShot(Thrower thrower, Grabber grabber, Shot shot)
    {
        _aliveBefore = new Dictionary<Enemy, string>();
        foreach (var e in Enemy.enemies)
            if (e != null && !e.IsDead) _aliveBefore[e] = e.name;

        float pull = Mathf.Clamp(shot.pull, thrower.MinPull, thrower.MaxPull);
        Vector2 dir = new Vector2(Mathf.Cos(shot.angle * Mathf.Deg2Rad), Mathf.Sin(shot.angle * Mathf.Deg2Rad));
        //the pouch is pulled the opposite way to the throw
        grabber.transform.position = thrower.anchor.position - (Vector3)(dir * pull);
        _thrown = thrower.loadedHog;
        _splitDone = false;
        _impactLogged = false;
        _launchTime = -1f;
        _current.results.Add(new ShotResult { hog = _thrown.GetType().Name });
        thrower.Throw();
        Enter(Stage.Flying);
    }

    static void WatchShot(GameManager gm, Thrower thrower)
    {
        var result = _current.results[_current.results.Count - 1];
        var shot = _current.shots[_shot];

        //the hog leaves the pouch after the band's snap animation, not at Throw(): split timing counts from the real launch
        if (_thrown != null && _thrown.IsLaunched && _launchTime < 0f) _launchTime = Time.time;

        if (_thrown != null && _thrown.IsLaunched && !_impactLogged)
        {
            if (shot.split >= 0f && !_splitDone && _thrown is ClusterHog cluster && _thrown.IsFlying &&
                Time.time - _launchTime >= shot.split)
            {
                result.impact = cluster.transform.position;
                result.split = true;
                _splitDone = true;
                _impactLogged = true;
                cluster.Split();
            }
            else if (_thrown.HasImpacted)
            {
                result.impact = _thrown.transform.position;
                _impactLogged = true;
            }
        }

        float elapsed = Time.time - _stageStart;
        bool over = gm != null && gm.IsOver;
        if (!over && elapsed < MinShotTime) return;

        if (!over)
        {
            bool still = Hog.airborne.Count == 0 && AllStill();
            if (still)
            {
                if (_stillSince < 0f) _stillSince = Time.time;
            }
            else _stillSince = -1f;

            bool settled = _stillSince >= 0f && Time.time - _stillSince >= SettleHold;
            bool lastHog = _shot == _current.shots.Count - 1;
            //between shots we also need the next hog sitting in the pouch
            bool ready = settled && (lastHog || thrower.IsLoaded || !HasStock());
            if (!ready && elapsed < ShotTimeout) return;
        }

        result.alive = Enemy.AliveCount;
        foreach (var pair in _aliveBefore)
            if (pair.Key == null || pair.Key.IsDead) result.popped.Add(pair.Value);
        result.bossHp = BossHp();

        _shot++;
        bool outOfShots = _shot >= _current.shots.Count;
        bool won = Enemy.AliveCount == 0;
        if (over || won || outOfShots || (!HasStock() && !thrower.IsLoaded))
        {
            EndSequence(gm);
            return;
        }
        Enter(Stage.Aiming);
    }

    static void EndSequence(GameManager gm)
    {
        _current.won = Enemy.AliveCount == 0;
        _current.over = gm != null && gm.IsOver;
        _current.score = gm != null ? gm.Score : 0;
        Append(JsonUtility.ToJson(_current));
        _seq++;
        if (_seq >= _plan.sequences.Count)
        {
            Append("{\"done\":true}");
            Finish();
            return;
        }
        StartSequence();
    }

    //every block and hen of the level's block set
    static IEnumerable<Transform> LevelPieces(GameManager gm)
    {
        foreach (var rb in UnityEngine.Object.FindObjectsByType<Rigidbody2D>(FindObjectsSortMode.None))
            if (rb.transform.parent != null && rb.transform.parent.name == gm.Level.blockSet.name) yield return rb.transform;
    }

    static bool HasStock() => UnityEngine.Object.FindFirstObjectByType<HogStock>().Count > 0;

    static int BossHp()
    {
        foreach (var e in Enemy.enemies)
            if (e != null && e.HitPoints > 1) return e.HitPoints;
        return 0;
    }

    static bool AllStill()
    {
        foreach (var rb in UnityEngine.Object.FindObjectsByType<Rigidbody2D>(FindObjectsSortMode.None))
        {
            if (!rb.simulated || rb.bodyType != RigidbodyType2D.Dynamic) continue;
            if (rb.linearVelocity.sqrMagnitude > StillSpeed * StillSpeed) return false;
        }
        return true;
    }

    static void Finish()
    {
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        Time.timeScale = _savedTimeScale;
        Time.captureDeltaTime = _savedCaptureDelta;
        RestoreProgress();
        _plan = null;
        if (_queue.Count > 0 && EditorApplication.isPlaying) RunNext();
    }

    static void Append(string line) => File.AppendAllText(_outPath, line + "\n");

    static string JsonString(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ") + "\"";

    static void SaveProgress(int levelCount)
    {
        _savedInts = new Dictionary<string, int>();
        foreach (var key in LevelProgress.SaveKeys(levelCount))
            _savedInts[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : int.MinValue;
    }

    static void RestoreProgress()
    {
        foreach (var pair in _savedInts)
        {
            if (pair.Value == int.MinValue) PlayerPrefs.DeleteKey(pair.Key);
            else PlayerPrefs.SetInt(pair.Key, pair.Value);
        }
        PlayerPrefs.Save();
    }
}
