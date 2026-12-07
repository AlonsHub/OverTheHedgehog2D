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
        public List<Shot> shots = new List<Shot>();
    }

    [Serializable]
    public class Plan
    {
        public int level;
        public float timeScale = 4f;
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
    }

    //how long a shot may take to play out before we stop waiting, in game seconds
    const float ShotTimeout = 12f;
    //nothing may move faster than this for SettleHold seconds for the garden to count as still
    const float StillSpeed = 0.08f;
    const float SettleHold = 0.6f;
    //an exploding hog sits on its fuse for about a second after landing: never call it settled before this
    const float MinShotTime = 2.2f;
    const float LoadTimeout = 15f;


    enum Stage { Loading, Aiming, Flying, Settling, Done }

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
    static HashSet<Enemy> _aliveBefore;
    static Dictionary<string, int> _savedInts;
    static float _savedTimeScale;

    public static bool Running => _plan != null;

    //plan is a JSON Plan; results go to outPath (overwritten), one JSON object per line, then a final {"done":true}
    public static void Run(string planJson, string outPath)
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("LevelPlaytest: enter play mode first");
        if (Running)
            throw new InvalidOperationException("LevelPlaytest: a playtest is already running");
        var plan = JsonUtility.FromJson<Plan>(planJson);
        if (plan == null || plan.sequences.Count == 0)
            throw new ArgumentException("LevelPlaytest: the plan has no sequences");
        var catalogue = LevelCatalogue.Load();
        if (catalogue == null || plan.level < 0 || plan.level >= catalogue.Count)
            throw new ArgumentException($"LevelPlaytest: no level {plan.level} in the catalogue");
        if (plan.timeScale <= 0f || plan.timeScale > 10f)
            throw new ArgumentException($"LevelPlaytest: timeScale {plan.timeScale} must be in (0, 10]");

        _plan = plan;
        _outPath = outPath;
        File.WriteAllText(outPath, "");
        SaveProgress(catalogue.Count);
        _savedTimeScale = Time.timeScale;
        _seq = 0;
        StartSequence();
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    public static void Abort()
    {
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
        _current = new SequenceResult { level = _plan.level, sequence = _seq, shots = _plan.sequences[_seq].shots };
        _shot = 0;
        Time.timeScale = _plan.timeScale;
        LevelProgress.Play(_plan.level);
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
                if (gm == null || thrower == null || grabber == null || gm.LevelIndex != _plan.level)
                {
                    if (Time.time - _stageStart > LoadTimeout) throw new TimeoutException("level did not load");
                    return;
                }
                if (!thrower.IsLoaded || grabber.locked) return;
                if (_current.hensStart == 0) _current.hensStart = Enemy.AliveCount;
                Enter(Stage.Aiming);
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
        _aliveBefore = new HashSet<Enemy>();
        foreach (var e in Enemy.enemies)
            if (e != null && !e.IsDead) _aliveBefore.Add(e);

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
        foreach (var e in _aliveBefore)
            if (e == null || e.IsDead) result.popped.Add(e == null ? "?" : e.name);
        result.bossHp = BossHp();

        _shot++;
        bool outOfShots = _shot >= _current.shots.Count;
        bool won = Enemy.AliveCount == 0;
        if (over || won || outOfShots || (!HasStock() && !thrower.IsLoaded))
        {
            _current.won = won;
            _current.over = over;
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
            return;
        }
        Enter(Stage.Aiming);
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
        RestoreProgress();
        _plan = null;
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
