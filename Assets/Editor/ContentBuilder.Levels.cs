using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

//block sets, hog loadouts, level definitions and the catalogue
public static partial class ContentBuilder
{
    const string LevelDir = "Assets/Configs/Levels";
    //every block set is authored with its root here. the ground collider top is world y -3.65, so local 0.32
    static readonly Vector3 SetOrigin = new Vector3(2.63f, -3.968f, 0f);
    const float GroundY = 0.32f;

    //block set names: the one place each is written. the arrays below must stay in this file and in this order,
    //because static initialisers in different files of a partial class run in no fixed order
    const string BlockSetTutorial = "BlockSet_Tutorial";
    const string BlockSetLawn = "BlockSet_Lawn";
    const string BlockSetStand = "BlockSet_01";
    const string BlockSetTrellis = "BlockSet_03";
    const string BlockSetShelves = "BlockSet_04";
    const string BlockSetBoss = "BlockSet_Boss";
    //laid out by hand in the prefab editor: code only swaps their hens, rests them and skins them.
    //they may only hold upright blocks; a tilted plank needs a rest rule first
    static readonly string[] HandPlacedBlockSets = { BlockSetStand, BlockSetTrellis };
    //written entirely by BuildBlockSets
    static readonly string[] GeneratedBlockSets = { BlockSetTutorial, BlockSetLawn, BlockSetShelves, BlockSetBoss };
    public static readonly string[] BlockSetNames = HandPlacedBlockSets.Concat(GeneratedBlockSets).ToArray();

    //a hen spawns this far above whatever she stands on, so she starts just clear of it instead of in contact
    const float HenRestClearance = 0.02f;
    //pieces closer than this (sideways or in height) count as touching: Box2D's own default contact offset
    const float RestTolerance = 0.01f;
    //float round-trip noise: below this a piece already rests and is not rewritten (keeps re-runs git-clean)
    const float FloatNoise = 0.0001f;

    public enum RestMode { Apply, Verify }

    //the tutorial row: Hen_1 nearest the slingshot
    const int TutorialHenCount = 5;
    const float TutorialFirstHenX = -4.5f;
    const float TutorialHenSpacing = 2.5f;
    //a neutral pops at most one hen and a boom at most three (see CheckTutorialRow), so two throws leave one standing
    const int MostHensTwoThrowsPop = 4;
    //the rooster in the boss set; every other hen there is a guard
    const string BossName = "Boss";

    static void AddWoodKnock(GameObject block)
    {
        if (block.GetComponent<Rigidbody2D>() != null && block.GetComponent<WoodKnock>() == null)
            block.AddComponent<WoodKnock>();
    }

    //the hand-placed sets have plain-copy hens (green circles). swap them for the real hen prefab,
    //and give every block its knock
    public static void ReplaceEnemiesInBlockSets()
    {
        var henPrefab = LoadOrThrow<GameObject>($"{PrefabDir}/Enemy_01.prefab");
        foreach (var name in HandPlacedBlockSets)
        {
            var path = $"{PrefabDir}/{name}.prefab";
            LoadOrThrow<GameObject>(path);

            var root = PrefabUtility.LoadPrefabContents(path);
            int swapped = 0;
            foreach (var enemy in root.GetComponentsInChildren<Enemy>(true))
            {
                var go = enemy.gameObject;
                //already the real thing (a nested Enemy_01 instance): just make sure it isn't scaled up
                if (PrefabUtility.GetCorrespondingObjectFromSource(go) != null)
                {
                    go.transform.localScale = Vector3.one;
                    continue;
                }
                Vector3 pos = go.transform.localPosition;
                string goName = go.name;
                int sibling = go.transform.GetSiblingIndex();
                Object.DestroyImmediate(go);

                var hen = (GameObject)PrefabUtility.InstantiatePrefab(henPrefab, root.transform);
                hen.name = goName;
                hen.transform.localPosition = pos;
                hen.transform.SetSiblingIndex(sibling);
                swapped++;
            }
            foreach (Transform c in root.transform)
                if (c.GetComponent<Enemy>() == null) AddWoodKnock(c.gameObject);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"ContentBuilder: {name}: swapped {swapped} hens");
        }
    }

    //a wooden block cloned from the one the player already tuned (sprite, material, physics material)
    static GameObject BlockTemplate()
    {
        var set = LoadOrThrow<GameObject>($"{PrefabDir}/{BlockSetStand}.prefab");
        foreach (Transform c in set.transform)
        {
            var sr = c.GetComponent<SpriteRenderer>();
            if (c.GetComponent<Enemy>() == null && sr != null && sr.sharedMaterial != null && sr.sharedMaterial.name == "BrightWoodMat")
                return c.gameObject;
        }
        foreach (Transform c in set.transform)
            if (c.GetComponent<Enemy>() == null && c.GetComponent<BoxCollider2D>() != null)
                return c.gameObject;
        throw new System.Exception($"No block to use as a template in {BlockSetStand}");
    }

    static GameObject Block(GameObject template, Transform parent, string name, float x, float bottomY, float width, float height, Material material = null)
    {
        var block = (GameObject)Object.Instantiate(template, parent);
        block.name = name;
        block.transform.localPosition = new Vector3(x, bottomY + height * 0.5f, 0f);
        block.transform.localRotation = Quaternion.identity;
        block.transform.localScale = new Vector3(width, height, 1f);
        //skinned blocks keep their renderer on a GFX child
        var sr = block.GetComponentInChildren<SpriteRenderer>();
        if (material != null && sr != null) sr.sharedMaterial = material;
        var rb = block.GetComponent<Rigidbody2D>();
        if (rb != null) rb.mass = Mathf.Max(0.5f, width * height);
        AddWoodKnock(block);
        return block;
    }

    //a hen (or the boss) standing on bottomY, HenRestClearance clear of it
    static GameObject Hen(GameObject henPrefab, Transform parent, string name, float x, float bottomY)
    {
        var hen = (GameObject)PrefabUtility.InstantiatePrefab(henPrefab, parent);
        hen.name = name;
        hen.transform.localPosition = new Vector3(x, bottomY + HenRadius(henPrefab) + HenRestClearance, 0f);
        return hen;
    }

    //the hen's collider radius as she stands in a set. the prefab's collider is the only source
    static float HenRadius(GameObject hen)
    {
        if (!hen.TryGetComponent<CircleCollider2D>(out var circle))
            throw new MissingComponentException($"{hen.name} is a hen with no CircleCollider2D");
        var s = hen.transform.localScale;
        return circle.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
    }

    static T PrefabComponent<T>(string prefabName) where T : Component
    {
        var path = $"{PrefabDir}/{prefabName}.prefab";
        var component = LoadOrThrow<GameObject>(path).GetComponent<T>();
        if (component == null) throw new MissingComponentException($"{path} has no {typeof(T).Name} on its root");
        return component;
    }

    static ExplodingHog ExplodingHogPrefab() => PrefabComponent<ExplodingHog>("ExplodingHedgehog_01");

    //the tutorial must not be clearable before the cluster is thrown. that holds while no hog can touch two hens
    //at once, no blast kill circle or fling ring holds three hens, and there are more hens than two throws can
    //pop. it measures the set as built against the prefabs' numbers, and runs on every build, so a retune or a
    //hand edit that breaks the lesson fails the build
    static void CheckTutorialRow(Transform set)
    {
        var xs = set.Cast<Transform>().Where(c => c.TryGetComponent<Enemy>(out _)).Select(c => c.localPosition.x).OrderBy(x => x).ToList();
        var henCount = xs.Count;
        var spacing = henCount < 2 ? float.PositiveInfinity : xs.Zip(xs.Skip(1), (a, b) => b - a).Min();

        var hen = PrefabComponent<Enemy>("Enemy_01");
        var henCol = PrefabComponent<CircleCollider2D>("Enemy_01");
        var henRb = PrefabComponent<Rigidbody2D>("Enemy_01");
        var boom = ExplodingHogPrefab();
        var hogRadius = Mathf.Max(PrefabComponent<CircleCollider2D>("Hedgehog_01").radius, PrefabComponent<CircleCollider2D>("ExplodingHedgehog_01").radius);

        var touchBoth = 2f * (hogRadius + henCol.radius);
        //the push falls off linearly to nothing at its reach: inside this distance a hen leaves at crush speed or faster
        var flingRing = boom.ExplosionRadius * (1f - hen.CrushSpeed * henRb.mass / boom.ExplosionForce);
        var needed = Mathf.Max(touchBoth, boom.LethalRadius, flingRing);
        if (spacing <= needed)
            throw new System.InvalidOperationException($"Tutorial hens {spacing} apart can be cleared without the cluster: space them more than {needed:0.00} apart (hog and hen touch {touchBoth:0.00}, kill radius {boom.LethalRadius}, fling ring {flingRing:0.00})");
        if (henCount <= MostHensTwoThrowsPop)
            throw new System.InvalidOperationException($"Tutorial has {henCount} hens: a neutral and a boom can pop {MostHensTwoThrowsPop}, so it needs at least {MostHensTwoThrowsPop + 1}");
    }

    //the boss's guards must each cost their own blast: throws if one blast's kill circle could reach two of them at spawn
    static void CheckBossGuards(Transform set)
    {
        if (set.Find(BossName) == null)
            throw new System.InvalidOperationException($"{set.name} has no {BossName}");
        var guards = set.Cast<Transform>().Where(c => c.name != BossName && c.TryGetComponent<Enemy>(out _)).ToList();
        var killRadius = ExplodingHogPrefab().LethalRadius;
        for (var i = 0; i < guards.Count; i++)
            for (var j = i + 1; j < guards.Count; j++)
            {
                var d = Vector2.Distance(guards[i].localPosition, guards[j].localPosition);
                if (d <= 2f * killRadius)
                    throw new System.InvalidOperationException($"{set.name}: {guards[i].name} and {guards[j].name} are {d:0.00} apart: one blast (kill radius {killRadius}) would pop both. Keep them more than {2f * killRadius} apart");
            }
    }

    //everything a saved set must satisfy: it rests on its supports, and the tutorial and boss keep their lessons
    static void CheckBlockSet(string name, Transform set)
    {
        RestOnSupports(name, set, RestMode.Verify);
        if (name == BlockSetTutorial) CheckTutorialRow(set);
        if (name == BlockSetBoss) CheckBossGuards(set);
    }

    //builds a generated set under a fresh root, checks it and saves it. a failure anywhere leaves no half-built root behind
    static void BuildGeneratedBlockSet(string name, System.Action<Transform> build)
    {
        if (System.Array.IndexOf(GeneratedBlockSets, name) < 0)
            throw new System.InvalidOperationException($"ContentBuilder: {name} is not in GeneratedBlockSets, so it would never be skinned or checked");
        var root = new GameObject(name);
        try
        {
            build(root.transform);
            CheckBlockSet(name, root.transform);
        }
        catch
        {
            Object.DestroyImmediate(root);
            throw;
        }
        SavePrefab(root, $"{PrefabDir}/{name}.prefab");
    }

    public static void BuildBlockSets()
    {
        var template = BlockTemplate();
        var henPrefab = LoadOrThrow<GameObject>($"{PrefabDir}/Enemy_01.prefab");
        var bossPrefab = LoadOrThrow<GameObject>($"{PrefabDir}/Enemy_Boss.prefab");
        var boxMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Environment/Static/BoxesMat.mat");
        var woodMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Environment/Static/BrightWoodMat.mat");

        //tutorial "Garden Lesson": five hens in a row on open grass. a neutral pops one, a boom at most three, so
        //the row can't be cleared before the cluster is thrown. no wood: a shoved block would carry a hit to hens
        //the hog never reached
        BuildGeneratedBlockSet(BlockSetTutorial, t =>
        {
            float g = GroundY;
            for (var i = 0; i < TutorialHenCount; i++)
                Hen(henPrefab, t, $"Hen_{i + 1}", TutorialFirstHenX + i * TutorialHenSpacing, g);
        });

        //level 1 "Open Lawn": three hens out in the open, each a direct hit. one on the grass (a flat shot), one on a
        //crate (a little lob), one up a post (a higher lob). the post is short enough to lie flat before the wall
        BuildGeneratedBlockSet(BlockSetLawn, t =>
        {
            float g = GroundY;
            Hen(henPrefab, t, "Hen_Grass", -2.0f, g);
            Block(template, t, "Crate", 0.6f, g, 0.9f, 0.9f, boxMat);
            Hen(henPrefab, t, "Hen_Crate", 0.6f, g + 0.9f);
            Block(template, t, "Post", 2.8f, g, 0.5f, 2.0f, woodMat);
            Hen(henPrefab, t, "Hen_Post", 2.8f, g + 2.0f);
        });

        //level 4 "Potting Shelves": an open plant stand that steps up and back to the right, one hen on each shelf,
        //plus a crate in front with a hen on it and one hiding behind it. nothing roofs a hen: a split cluster's
        //minis rain down-right onto them. an early tap sweeps the crate pair and the low stand, a tap on the way up
        //a high lob sweeps the three stands
        BuildGeneratedBlockSet(BlockSetShelves, t =>
        {
            float g = GroundY;
            Block(template, t, "Crate", -3.6f, g, 0.9f, 0.9f, boxMat);
            Hen(henPrefab, t, "Hen_Crate", -3.6f, g + 0.9f);
            Hen(henPrefab, t, "Hen_Hiding", -2.5f, g);
            //stand A (low)
            Block(template, t, "PostA_L", -1.1f, g, 0.4f, 1.0f, woodMat);
            Block(template, t, "PostA_R", -0.1f, g, 0.4f, 1.0f, woodMat);
            Block(template, t, "ShelfA", -0.6f, g + 1.0f, 1.4f, 0.3f, woodMat);
            Hen(henPrefab, t, "Hen_A", -0.6f, g + 1.3f);
            //stand B (middle)
            Block(template, t, "PostB_L", 1.3f, g, 0.4f, 2.2f, woodMat);
            Block(template, t, "PostB_R", 2.3f, g, 0.4f, 2.2f, woodMat);
            Block(template, t, "ShelfB", 1.8f, g + 2.2f, 1.4f, 0.3f, woodMat);
            Hen(henPrefab, t, "Hen_B", 1.8f, g + 2.5f);
            //stand C (tall, at the back)
            Block(template, t, "PostC_L", 3.7f, g, 0.4f, 3.2f, woodMat);
            Block(template, t, "PostC_R", 4.7f, g, 0.4f, 3.2f, woodMat);
            Block(template, t, "ShelfC", 4.2f, g + 3.2f, 1.4f, 0.3f, woodMat);
            Hen(henPrefab, t, "Hen_C", 4.2f, g + 3.5f);
        });

        //boss "The Coop": the rooster sits in a plank coop that only a blast opens. his three guards stand more than
        //two kill radii apart, so no one blast's kill circle reaches two: one on a crate watchtower out front, one on
        //the roof, one behind the coop where only a lob or the cluster's rain reaches her
        BuildGeneratedBlockSet(BlockSetBoss, t =>
        {
            float g = GroundY;
            const float crate = 0.9f;
            //watchtower: crates never splinter, so it shields the coop's front wall from flat shots
            const float towerX = -3.4f;
            Block(template, t, "Crate_1", towerX, g, crate, crate, boxMat);
            Block(template, t, "Crate_2", towerX, g + crate, crate, crate, boxMat);
            Block(template, t, "Crate_3", towerX, g + 2f * crate, crate, crate, boxMat);
            Hen(henPrefab, t, "Hen_Gate", towerX, g + 3f * crate);
            //coop: plank walls and a plank roof resting on both. the rooster's headroom keeps a roof that drops flat
            //just under crush speed
            const float coopX = 1.0f, wallOffset = 1.9f, wallW = 0.6f, wallH = 3.2f, roofW = 4.8f, roofH = 0.4f;
            Block(template, t, "Wall_L", coopX - wallOffset, g, wallW, wallH, woodMat);
            Block(template, t, "Wall_R", coopX + wallOffset, g, wallW, wallH, woodMat);
            Block(template, t, "Roof", coopX, g + wallH, roofW, roofH, woodMat);
            Hen(bossPrefab, t, BossName, coopX, g);
            Hen(henPrefab, t, "Hen_Roof", coopX + 1.0f, g + wallH + roofH);
            //behind the coop, out of the direct line
            const float backX = 5.2f;
            Block(template, t, "Crate_Back", backX, g, crate, crate, boxMat);
            Hen(henPrefab, t, "Hen_Back", backX, g + crate);
        });

        AssetDatabase.SaveAssets();
        Debug.Log("ContentBuilder: block sets built");
    }

    //one block or hen of a set, measured from its collider in the set's local space
    sealed class RestPiece
    {
        readonly Transform transform;
        readonly Vector2 centreOffset, halfSize;
        public bool IsHen { get; }
        public string Name => transform.name;
        public float CentreX => transform.localPosition.x + centreOffset.x;
        public float Left => CentreX - halfSize.x;
        public float Right => CentreX + halfSize.x;
        public float Bottom => transform.localPosition.y + centreOffset.y - halfSize.y;
        public float Top => Bottom + halfSize.y * 2f;

        RestPiece(Transform transform, bool isHen, Vector2 centreOffset, Vector2 halfSize)
        {
            this.transform = transform;
            IsHen = isHen;
            this.centreOffset = centreOffset;
            this.halfSize = halfSize;
        }

        public bool OverlapsSideways(RestPiece other) => Mathf.Min(Right, other.Right) - Mathf.Max(Left, other.Left) > RestTolerance;

        public void MoveBottomTo(float bottom)
        {
            var p = transform.localPosition;
            p.y = bottom - centreOffset.y + halfSize.y;
            transform.localPosition = p;
        }

        public static RestPiece From(string set, Transform t)
        {
            if (Quaternion.Angle(t.localRotation, Quaternion.identity) > 0.01f)
                throw new System.InvalidOperationException($"{set}/{t.name} is rotated: sets hold upright blocks only, a tilted plank needs a rest rule first");
            Vector2 scale = t.localScale;
            if (t.TryGetComponent<Enemy>(out _))
            {
                if (!t.TryGetComponent<CircleCollider2D>(out var circle))
                    throw new MissingComponentException($"{set}/{t.name} is a hen with no CircleCollider2D");
                var r = HenRadius(t.gameObject);
                return new RestPiece(t, true, Vector2.Scale(circle.offset, scale), new Vector2(r, r));
            }
            if (t.TryGetComponent<BoxCollider2D>(out var box))
            {
                var size = Vector2.Scale(box.size, scale);
                return new RestPiece(t, false, Vector2.Scale(box.offset, scale), new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y)) * 0.5f);
            }
            throw new System.InvalidOperationException($"{set}/{t.name} is neither a block (BoxCollider2D) nor a hen (Enemy); a set holds only those");
        }
    }

    //rests a set bottom to top: each block on the highest block under its footprint (or the ground), each hen
    //HenRestClearance above that. Apply moves pieces onto their rest height (x, size and order stay as authored)
    //and returns a log of what moved; Verify throws on the first piece that isn't resting. both throw when a piece
    //would tip off what holds it up, stand on a hen, or sinks into what's under it
    public static string RestOnSupports(string set, Transform root, RestMode mode)
    {
        var pieces = root.Cast<Transform>().Select(t => RestPiece.From(set, t)).OrderBy(p => p.Bottom).ToList();
        var rested = new List<RestPiece>();
        var log = new System.Text.StringBuilder();
        foreach (var piece in pieces)
        {
            var under = rested.Where(r => r.OverlapsSideways(piece)).ToList();
            var blocksUnder = under.Where(r => !r.IsHen).ToList();
            var floor = blocksUnder.Select(b => b.Top).DefaultIfEmpty(GroundY).Max();
            var supports = blocksUnder.Where(b => b.Top >= floor - RestTolerance).ToList();
            if (supports.Count > 0)
            {
                var spanLeft = supports.Min(s => s.Left);
                var spanRight = supports.Max(s => s.Right);
                if (piece.CentreX < spanLeft || piece.CentreX > spanRight)
                    throw new System.InvalidOperationException($"{set}/{piece.Name}: centre x {piece.CentreX:0.###} is not over what holds it up ({spanLeft:0.###} to {spanRight:0.###}), it would tip off");
            }
            var bottom = piece.IsHen ? floor + HenRestClearance : floor;
            var henUnder = under.FirstOrDefault(r => r.IsHen && r.Top > bottom + RestTolerance);
            if (henUnder != null)
                throw new System.InvalidOperationException($"{set}/{piece.Name} would rest on hen {henUnder.Name}; nothing in a set stands on a hen");
            if (piece.Bottom < floor - RestTolerance)
                throw new System.InvalidOperationException($"{set}/{piece.Name} intersects what is under it: bottom {piece.Bottom:0.###} is below the top it stands on {floor:0.###}; fix the layout by hand");

            var drift = piece.Bottom - bottom;
            if (mode == RestMode.Verify && Mathf.Abs(drift) > RestTolerance)
                throw new System.InvalidOperationException($"{set}/{piece.Name} is not resting: bottom {piece.Bottom:0.###} should be {bottom:0.###}. Run Over The Hedgehog/Build/Rest Hand-Placed Sets, or fix the layout");
            if (mode == RestMode.Apply && Mathf.Abs(drift) > FloatNoise)
            {
                log.AppendLine($"{piece.Name}: bottom {piece.Bottom:0.###} -> {bottom:0.###}");
                piece.MoveBottomTo(bottom);
            }
            rested.Add(piece);
        }
        return log.ToString();
    }

    //hand placement left blocks and hens floating, so they dropped when a level started. rests every piece of the
    //hand-placed sets on what's under it. safe to re-run after a hand edit: a set that already rests is left alone
    [MenuItem("Over The Hedgehog/Build/Rest Hand-Placed Sets")]
    public static void RestHandPlacedSets()
    {
        foreach (var name in HandPlacedBlockSets)
        {
            var path = $"{PrefabDir}/{name}.prefab";
            LoadOrThrow<GameObject>(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var moved = RestOnSupports(name, root.transform, RestMode.Apply);
                if (moved.Length == 0)
                {
                    Debug.Log($"ContentBuilder: {name}: already resting");
                    continue;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.LogWarning($"ContentBuilder: {name}: rested pieces that floated\n{moved}");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
    }

    //every saved set must rest and keep its lesson: a hand edit or a prefab retune that breaks one stops the build
    public static void VerifyBlockSets()
    {
        foreach (var name in BlockSetNames)
        {
            var path = $"{PrefabDir}/{name}.prefab";
            LoadOrThrow<GameObject>(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try { CheckBlockSet(name, root.transform); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Debug.Log($"ContentBuilder: {BlockSetNames.Length} block sets rest on their supports and keep their lessons");
    }

    static HogLoadout Loadout(string name, params (HogType type, int amount)[] entries)
    {
        if (entries.Length == 0)
            throw new System.ArgumentException($"ContentBuilder: loadout {name} has no hogs");
        foreach (var (type, amount) in entries)
            if (amount <= 0)
                throw new System.ArgumentException($"ContentBuilder: loadout {name} has {amount} x {type}, every entry needs at least one hog");

        EnsureFolder(LevelDir);
        string path = $"{LevelDir}/Loadout_{name}.asset";
        var loadout = AssetDatabase.LoadAssetAtPath<HogLoadout>(path);
        if (loadout == null)
        {
            loadout = ScriptableObject.CreateInstance<HogLoadout>();
            AssetDatabase.CreateAsset(loadout, path);
        }
        var so = new SerializedObject(loadout);
        var list = so.FindProperty("entries");
        list.ClearArray();
        for (int i = 0; i < entries.Length; i++)
        {
            list.InsertArrayElementAtIndex(i);
            var e = list.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("type").enumValueIndex = (int)entries[i].type;
            e.FindPropertyRelative("amount").intValue = entries[i].amount;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return loadout;
    }

    static LevelDefinition Level(string fileName, string title, string blurb, string blockSet, HogLoadout loadout, bool boss, bool tutorial = false)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new System.ArgumentException($"Level {fileName} has no title");
        if (string.IsNullOrWhiteSpace(blurb) || blurb.Length > LevelCardBlurbMaxLength)
            throw new System.ArgumentException($"Level {fileName}: blurb must be 1-{LevelCardBlurbMaxLength} characters, got {blurb?.Length ?? 0}");

        string path = $"{LevelDir}/{fileName}.asset";
        var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
        if (level == null)
        {
            level = ScriptableObject.CreateInstance<LevelDefinition>();
            AssetDatabase.CreateAsset(level, path);
        }
        level.title = title;
        level.blurb = blurb;
        level.blockSet = LoadOrThrow<GameObject>($"{PrefabDir}/{blockSet}.prefab");
        level.blockSetPosition = SetOrigin;
        level.loadout = loadout;
        level.isBoss = boss;
        level.isTutorial = tutorial;
        EditorUtility.SetDirty(level);
        return level;
    }

    //each level leads with the hog it introduces. stars count spare hogs, so the tutorial to level 3 leave 2 spare
    //on a clean run (3 daisies) and level 4 and the boss leave 1 (2 daisies; 3 needs an expert shot)
    public static void BuildLevels()
    {
        var levels = new List<LevelDefinition>
        {
            Level("Level_00_Tutorial", "Garden Lesson", "Optional. Learn the ropes: a throw, a boom, and a split.", BlockSetTutorial,
                Loadout("Tutorial", (HogType.Neutral, 1), (HogType.Exploding, 1), (HogType.Cluster, 2), (HogType.Neutral, 1)), false, true),
            Level("Level_01", "Open Lawn", "Hens out in the open. Pull back, aim and bonk them!", BlockSetLawn,
                Loadout("L1", (HogType.Neutral, 5)), false),
            Level("Level_02", "Fence Post", "The red hog goes BOOM after it lands. Drop it next to the hens!", BlockSetStand,
                Loadout("L2", (HogType.Exploding, 1), (HogType.Neutral, 1), (HogType.Exploding, 1), (HogType.Neutral, 1)), false),
            Level("Level_03", "The Big Trellis", "Cluster hog first! Tap anywhere while it flies to split it.", BlockSetTrellis,
                Loadout("L3", (HogType.Cluster, 1), (HogType.Exploding, 1), (HogType.Neutral, 1), (HogType.Exploding, 1), (HogType.Neutral, 1), (HogType.Exploding, 1), (HogType.Neutral, 1)), false),
            Level("Level_04", "Potting Shelves", "Tap early: the minis rain down and to the right, onto the hens.", BlockSetShelves,
                Loadout("L4", (HogType.Cluster, 3), (HogType.Neutral, 1)), false),
            Level("Level_05", "The Coop", "Blast the coop open. The big rooster needs several good hits.", BlockSetBoss,
                Loadout("Boss", (HogType.Neutral, 1), (HogType.Exploding, 1), (HogType.Cluster, 1), (HogType.Exploding, 1), (HogType.Neutral, 1), (HogType.Cluster, 1)), true),
        };

        EnsureFolder("Assets/Resources");
        string catPath = $"Assets/Resources/{LevelCatalogue.ResourcePath}.asset";
        var catalogue = AssetDatabase.LoadAssetAtPath<LevelCatalogue>(catPath);
        if (catalogue == null)
        {
            catalogue = ScriptableObject.CreateInstance<LevelCatalogue>();
            AssetDatabase.CreateAsset(catalogue, catPath);
        }
        var so = new SerializedObject(catalogue);
        var list = so.FindProperty("levels");
        list.ClearArray();
        for (int i = 0; i < levels.Count; i++)
        {
            list.InsertArrayElementAtIndex(i);
            list.GetArrayElementAtIndex(i).objectReferenceValue = levels[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        AssetDatabase.SaveAssets();
        Debug.Log("ContentBuilder: levels built");
    }
}
