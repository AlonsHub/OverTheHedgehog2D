using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

//UI in the three scenes: HUD + result window in GameScene, the start menu, the level map
public static partial class ContentBuilder
{
    static Sprite UiSprite(string name) => LoadOrThrow<Sprite>($"Assets/Art/UI/{name}.png");

    //the score daisies: a 2-frame sheet, open daisy (earned) | closed bud (not yet)
    static (Sprite earned, Sprite unearned) DaisySprites()
    {
        const string path = "Assets/Art/UI/StarDaisy.png";
        var sprites = SpriteSheetImporter.LoadSprites(path);
        if (sprites.Length < 2) { SpriteSheetImporter.ImportBands(path, 100f); sprites = SpriteSheetImporter.LoadSprites(path); }
        return (sprites[0], sprites[1]);
    }

    //GameObject.Find skips inactive objects, which is how rebuilds used to pile up hidden result windows.
    //this removes every scene object with the name, active or not
    static void DestroyAllNamed(string name)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t != null && t.name == name && t.gameObject.scene.IsValid()) Object.DestroyImmediate(t.gameObject);
    }

    static RectTransform Rect(GameObject go, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
    {
        var rt = go.GetComponent<RectTransform>();
        if (rt == null) rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
        rt.anchoredPosition = anchoredPos; rt.sizeDelta = size;
        rt.pivot = new Vector2(0.5f, 0.5f);
        return rt;
    }

    static GameObject UiObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        go.layer = LayerMask.NameToLayer("UI");
        return go;
    }

    static Image ImageAt(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 pos, Vector2 size, bool preserveAspect = true)
    {
        var go = UiObject(name, parent);
        Rect(go, anchor, anchor, pos, size);
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = preserveAspect;
        img.raycastTarget = false;
        return img;
    }

    static Image Stretched(string name, Transform parent, Sprite sprite, Color color)
    {
        var go = UiObject(name, parent);
        var rt = Rect(go, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        return img;
    }

    //every canvas scales the same way: the game is landscape only, so the UI keeps a fixed 1080 height and
    //wider or narrower screens only gain or lose width
    static readonly Vector2 UiReferenceResolution = new Vector2(1920f, 1080f);
    const float UiMatchHeight = 1f;

    static void ConfigureScaler(CanvasScaler scaler)
    {
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = UiReferenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = UiMatchHeight;
    }

    static Canvas MakeCanvas(string name, int sortOrder = 0)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortOrder;
        ConfigureScaler(go.AddComponent<CanvasScaler>());
        go.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    //a full-canvas child that shrinks to the screen's safe area at runtime: HUD and buttons go under it,
    //full-screen layers stay on the canvas itself
    const string SafeAreaName = "SafeArea";

    static RectTransform SafeRoot(Canvas canvas)
    {
        var go = UiObject(SafeAreaName, canvas.transform);
        var rt = Rect(go, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        go.AddComponent<SafeArea>();
        return rt;
    }

    static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        go.AddComponent<StandaloneInputModule>();
    }

    static Camera EnsureCamera()
    {
        var cam = Camera.main;
        if (cam != null) return cam;
        var go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color32(0x8E, 0xC5, 0xE8, 0xFF);
        go.AddComponent<AudioListener>();
        return cam;
    }

    // ---------------------------------------------------------------- GameScene

    //the HUD row: the hog counter and score tags sit in it, this far in from the safe area's edges; Restart and the
    //advice plank hang from its bottom
    const float HudInset = 30f;
    const float HudTop = -24f;
    const float HudRowBottom = -120f;
    static readonly Vector2 HogTagSize = new Vector2(190f, 84f);
    static readonly Vector2 ScoreTagSize = new Vector2(330f, 84f);
    const float HudTagScale = 192f / 84f;
    const float HogIconSize = 60f;
    static readonly Vector2 RestartFace = new Vector2(250f, 72f);

    //the advice plank's slot, top centre hanging from the HUD row: the tutorial hints and the level card take
    //turns in it. 740 wide so it clears the Restart button down to a 1.23:1 screen; anything narrower gets the web
    //page's "make the window wider" card
    static readonly Vector2 AdvicePlankSize = new Vector2(740f, 240f);
    const float AdvicePlankScale = 2.4f;
    const float AdvicePlankTop = HudRowBottom;
    //the level card's blurb box holds 2 lines of 32px text (about 40 characters each); BuildLevels refuses longer blurbs
    const int LevelCardBlurbMaxLength = 80;
    const float AdviceTitleHeight = 48f;
    static readonly Vector2 TutorialNextFace = new Vector2(240f, 76f);
    const float ColumnGutter = 24f;

    //the results panel: rows of title, daisies, scores and the record ribbon, then the button row
    static readonly Vector2 ResultPanelSize = new Vector2(1040f, 800f);
    const float ResultPanelScale = 1.5f;
    const float ResultButtonRowHeight = 120f;
    const float ResultRowWidth = 900f;
    static readonly Vector2 RibbonSize = new Vector2(440f, 84f);

    static (RectTransform root, RectTransform content) AdvicePlank(Transform parent)
    {
        var (root, _, content) = ParchmentPanel("Plank", parent, new Vector2(0.5f, 1f), new Vector2(0f, AdvicePlankTop - AdvicePlankSize.y * 0.5f), AdvicePlankSize, AdvicePlankScale);
        return (root, content);
    }

    static void SetPivotKeepingPosition(RectTransform rt, Vector2 pivot, Vector2 anchoredPosition)
    {
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPosition;
    }

    public static void BuildGameSceneUI()
    {
        FitProblems.Clear();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Single);

        //the level now spawns its own block set
        var oldSet = GameObject.Find("BlockSet_01");
        if (oldSet != null) Object.DestroyImmediate(oldSet);

        //one long floor under the whole garden: the ground sprite has a collider only under the right half,
        //so anything landing left of the structures used to fall out of the world
        var floor = GameObject.Find("GroundFloor");
        if (floor == null) floor = new GameObject("GroundFloor");
        floor.transform.position = new Vector3(2f, -5.65f, 0f);
        var floorCol = floor.GetComponent<BoxCollider2D>();
        if (floorCol == null) floorCol = floor.AddComponent<BoxCollider2D>();
        floorCol.size = new Vector2(60f, 4f); //top edge at y -3.65, same as the existing ground collider
        floorCol.offset = Vector2.zero;
        //the floor and the wall share the painted ground's physics material
        var groundGo = GameObject.Find("Ground (1)");
        var groundCol = groundGo != null ? groundGo.GetComponent<Collider2D>() : null;
        if (groundCol == null) throw new MissingReferenceException("BuildGameSceneUI: GameScene has no 'Ground (1)' collider to take the ground material from");
        floorCol.sharedMaterial = groundCol.sharedMaterial;

        //the camera keeps the wall on the right screen edge, so wide screens see further left than the two painted
        //ground tiles reach: one more copy of the left tile carries the ground on (looks only, the floor collides)
        var leftGround = GameObject.Find("Ground");
        var leftGroundSr = leftGround != null ? leftGround.GetComponent<SpriteRenderer>() : null;
        if (leftGroundSr == null) throw new MissingReferenceException("BuildGameSceneUI: GameScene has no 'Ground' sprite to extend");
        DestroyAllNamed("Ground (Far Left)");
        var farLeft = new GameObject("Ground (Far Left)");
        farLeft.transform.SetParent(leftGround.transform.parent, false);
        farLeft.transform.localPosition = leftGround.transform.localPosition + Vector3.left * leftGroundSr.size.x;
        farLeft.transform.localScale = leftGround.transform.localScale;
        var farLeftSr = farLeft.AddComponent<SpriteRenderer>();
        farLeftSr.sprite = leftGroundSr.sprite;
        farLeftSr.sharedMaterial = leftGroundSr.sharedMaterial;
        farLeftSr.drawMode = leftGroundSr.drawMode;
        farLeftSr.size = leftGroundSr.size;
        farLeftSr.color = leftGroundSr.color;
        farLeftSr.sortingLayerID = leftGroundSr.sortingLayerID;
        farLeftSr.sortingOrder = leftGroundSr.sortingOrder;

        //invisible wall a fixed distance right of each level's structure (it used to chase the screen edge)
        var wall = GameObject.Find("LevelWallRight");
        if (wall == null) wall = new GameObject("LevelWallRight");
        if (wall.GetComponent<BoxCollider2D>() == null) wall.AddComponent<BoxCollider2D>();
        var levelWall = wall.GetComponent<LevelWall>();
        if (levelWall == null) levelWall = wall.AddComponent<LevelWall>();
        wall.GetComponent<BoxCollider2D>().sharedMaterial = groundCol.sharedMaterial;

        //the pouch follows the pointer on the z = 0 plane now; the big 3D box it used to raycast against is gone
        DestroyAllNamed("Bg_RaycastTrap");

        var stock = Object.FindFirstObjectByType<HogStock>();
        var thrower = Object.FindFirstObjectByType<Thrower>();
        if (stock == null || thrower == null) throw new MissingReferenceException("BuildGameSceneUI: GameScene has no HogStock or Thrower");

        //the camera frames the level for whatever screen it's on
        var cam = Camera.main;
        if (cam == null) throw new MissingReferenceException("BuildGameSceneUI: GameScene has no main camera");
        var slingshotSprite = thrower.GetComponent<SpriteRenderer>();
        if (slingshotSprite == null) throw new MissingComponentException("BuildGameSceneUI: the Thrower has no SpriteRenderer (run DressThrower)");
        var fitter = cam.GetComponent<CameraFitter>();
        if (fitter == null) fitter = cam.gameObject.AddComponent<CameraFitter>();
        {
            var fso = new SerializedObject(fitter);
            fso.FindProperty("thrower").objectReferenceValue = thrower;
            fso.FindProperty("slingshot").objectReferenceValue = slingshotSprite;
            fso.FindProperty("stock").objectReferenceValue = stock;
            fso.FindProperty("wall").objectReferenceValue = levelWall;
            fso.FindProperty("ground").objectReferenceValue = floorCol;
            fso.ApplyModifiedPropertiesWithoutUndo();
        }

        var canvasGo = GameObject.Find("Canvas");
        var canvas = canvasGo != null ? canvasGo.GetComponent<Canvas>() : MakeCanvas("Canvas");
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        ConfigureScaler(scaler);

        //the hog counter is a scene object, not built here: lift it out before the old safe area goes
        var counter = GameObject.Find("HogCounter");
        if (counter == null) throw new MissingReferenceException("BuildGameSceneUI: GameScene has no HogCounter");
        counter.transform.SetParent(canvas.transform, false);
        DestroyAllNamed(SafeAreaName);
        var safe = SafeRoot(canvas);

        //hog counter: the scene object keeps its HogCounterHUD and becomes a wooden tag with the hog icon and the number
        foreach (var o in counter.GetComponents<Outline>()) Object.DestroyImmediate(o);
        var oldCounterText = counter.GetComponent<Text>();
        if (oldCounterText != null) Object.DestroyImmediate(oldCounterText);
        for (int i = counter.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(counter.transform.GetChild(i).gameObject);
        {
            var rt = counter.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(HudInset, HudTop);
            rt.sizeDelta = HogTagSize;
            var (tag, area) = HudTag("Tag", counter.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, HogTagSize, HudTagScale);
            var icon = ImageAt("Icon", tag, PieceSprite(UiPiece.IconHog), new Vector2(0f, 0.5f), new Vector2(HogIconSize * 0.5f + 10f, 2f), Vector2.one * HogIconSize);
            var numberBox = UiObject("NumberBox", area).GetComponent<RectTransform>();
            Stretch(numberBox, new Vector2(HogIconSize - 10f, 0f), Vector2.zero);
            var number = TextIn("Number", numberBox, "5", TextRole.HudNumber);
            var hud = counter.GetComponent<HogCounterHUD>();
            if (hud == null) throw new MissingComponentException("BuildGameSceneUI: the HogCounter has no HogCounterHUD");
            var hso = new SerializedObject(hud);
            hso.FindProperty("label").objectReferenceValue = number;
            hso.FindProperty("format").stringValue = "{0}";
            hso.ApplyModifiedPropertiesWithoutUndo();
            icon.transform.SetAsLastSibling();
        }

        //score, top right, on its own tag
        DestroyAllNamed("ScoreHUD");
        {
            var scoreGo = UiObject("ScoreHUD", safe);
            var srt = Rect(scoreGo, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, ScoreTagSize);
            SetPivotKeepingPosition(srt, new Vector2(1f, 1f), new Vector2(-HudInset, HudTop));
            var (_, area) = HudTag("Tag", scoreGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, ScoreTagSize, HudTagScale);
            const string scoreFormat = "<size=70%>Score</size>  {0:N0}";
            var scoreText = TextIn("Label", area, string.Format(scoreFormat, 0), TextRole.HudNumber);
            CheckTextFits(scoreText, new[] { string.Format(scoreFormat, 99999) });
            var hud = scoreGo.AddComponent<ScoreHUD>();
            var s = new SerializedObject(hud);
            s.FindProperty("label").objectReferenceValue = scoreText;
            s.FindProperty("format").stringValue = scoreFormat;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        //restart: a terracotta button under the score so any level can be retried without the map; its right edge
        //lines up with the score tag's
        DestroyAllNamed("RestartButton");
        var restart = RaisedButton("RestartButton", safe, ButtonColour.Terracotta, "Restart", new Vector2(1f, 1f), Vector2.zero, RestartFace);
        SetPivotKeepingPosition((RectTransform)restart.transform, new Vector2(1f, 1f), new Vector2(-HudInset, HudRowBottom));
        restart.gameObject.AddComponent<RestartButton>();

        //result window
        DestroyAllNamed("ResultWindow");
        var rwGo = UiObject("ResultWindow", canvas.transform);
        var rwRt = Rect(rwGo, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        rwRt.offsetMin = Vector2.zero; rwRt.offsetMax = Vector2.zero;
        var dim = rwGo.AddComponent<Image>();
        dim.color = new Color(0.15f, 0.1f, 0.05f, 0.5f);
        dim.raycastTarget = true;
        var rw = rwGo.AddComponent<ResultWindow>();

        var (panelRoot, panelFrame, content) = ParchmentPanel("Panel", rwGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), ResultPanelSize, ResultPanelScale);
        panelFrame.raycastTarget = true;

        //title, daisies, scores and the record ribbon stack from the top; a hidden row closes up
        var rows = UiObject("Rows", content).GetComponent<RectTransform>();
        Stretch(rows, new Vector2(0f, ResultButtonRowHeight), Vector2.zero);
        var stack = rows.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.childAlignment = TextAnchor.UpperCenter;
        stack.spacing = 4f;
        stack.childControlWidth = false; stack.childControlHeight = true;
        stack.childForceExpandWidth = false; stack.childForceExpandHeight = false;

        var rwso = new SerializedObject(rw);
        var title = TextRow("Title", rows, "Level clear!", TextRole.PanelTitle, new Vector2(ResultRowWidth, 72f));
        CheckTextFits(title, new[] { "winTitle", "bossWinTitle", "loseTitle" }.Select(p => rwso.FindProperty(p).stringValue));
        var daisyRow = UiObject("Daisies", rows);
        Rect(daisyRow, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(ResultRowWidth, 124f));
        daisyRow.AddComponent<LayoutElement>().preferredHeight = 124f;
        var daisy = DaisySprites();
        var stars = new Image[LevelProgress.MaxStars];
        for (int i = 0; i < LevelProgress.MaxStars; i++)
            stars[i] = ImageAt($"Star_{i + 1}", daisyRow.transform, daisy.earned, new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 124f, 0f), Vector2.one * (i == 1 ? 120f : 100f));
        var score = TextRow("Score", rows, "Score  0", TextRole.ResultScore, new Vector2(ResultRowWidth, 60f));
        CheckTextFits(score, new[] { $"Score  {99999:N0}" });
        var best = TextRow("Best", rows, "Best  0", TextRole.ResultBest, new Vector2(ResultRowWidth, 44f));
        CheckTextFits(best, new[] { $"Best  {99999:N0}" });
        var bonus = TextRow("Bonus", rows, "+500 for spared hogs", TextRole.ResultBonus, new Vector2(ResultRowWidth, 40f));
        CheckTextFits(bonus, new[] { $"+{9999:N0} for spared hogs" });
        var ribbonScale = 192f / RibbonSize.y;
        var ribbon = PieceImage("RecordRibbon", rows, UiPiece.Ribbon, ribbonScale);
        Rect(ribbon.gameObject, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, RibbonSize);
        ribbon.gameObject.AddComponent<LayoutElement>().preferredHeight = RibbonSize.y;
        TextIn("Label", TextArea("LabelArea", ribbon.rectTransform, UiPiece.Ribbon, ribbonScale), "New record!", TextRole.Ribbon);

        //the button row: Map, Play again, Next; nothing decorative shares it
        var buttonRow = UiObject("Buttons", content).GetComponent<RectTransform>();
        buttonRow.anchorMin = new Vector2(0f, 0f); buttonRow.anchorMax = new Vector2(1f, 0f); buttonRow.pivot = new Vector2(0.5f, 0f);
        buttonRow.anchoredPosition = Vector2.zero; buttonRow.sizeDelta = new Vector2(0f, ResultButtonRowHeight);
        var bottom = new Vector2(0.5f, 0f);
        var mapBtn = RaisedButton("MapButton", buttonRow, ButtonColour.Terracotta, "Map", bottom, Vector2.zero, new Vector2(230f, 92f));
        var againBtn = RaisedButton("PlayAgainButton", buttonRow, ButtonColour.Green, "Play again", bottom, Vector2.zero, new Vector2(330f, 100f));
        var nextBtn = RaisedButton("NextButton", buttonRow, ButtonColour.Green, "Next  >", bottom, Vector2.zero, new Vector2(270f, 92f), primary: true);
        SetPivotKeepingPosition((RectTransform)mapBtn.transform, bottom, new Vector2(-320f, 4f));
        SetPivotKeepingPosition((RectTransform)againBtn.transform, bottom, new Vector2(0f, 4f));
        SetPivotKeepingPosition((RectTransform)nextBtn.transform, bottom, new Vector2(340f, 4f));

        rwso.FindProperty("panel").objectReferenceValue = panelRoot;
        rwso.FindProperty("titleLabel").objectReferenceValue = title;
        rwso.FindProperty("scoreLabel").objectReferenceValue = score;
        rwso.FindProperty("bestLabel").objectReferenceValue = best;
        rwso.FindProperty("bonusLabel").objectReferenceValue = bonus;
        rwso.FindProperty("recordRibbon").objectReferenceValue = ribbon.gameObject;
        rwso.FindProperty("playAgainButton").objectReferenceValue = againBtn;
        rwso.FindProperty("nextButton").objectReferenceValue = nextBtn;
        rwso.FindProperty("mapButton").objectReferenceValue = mapBtn;
        rwso.FindProperty("earnedSprite").objectReferenceValue = daisy.earned;
        rwso.FindProperty("unearnedSprite").objectReferenceValue = daisy.unearned;
        var starsProp = rwso.FindProperty("stars");
        starsProp.arraySize = LevelProgress.MaxStars;
        for (int i = 0; i < LevelProgress.MaxStars; i++) starsProp.GetArrayElementAtIndex(i).objectReferenceValue = stars[i];
        rwso.ApplyModifiedPropertiesWithoutUndo();
        LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
        rwGo.SetActive(false);

        //tutorial plank: the advice slot, only wakes up on tutorial levels. the holder covers the safe area so
        //everything in it anchors to the screen, never to a point
        DestroyAllNamed("TutorialHints");
        var tutGo = UiObject("TutorialHints", safe);
        var tutRt = Rect(tutGo, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        tutRt.offsetMin = Vector2.zero; tutRt.offsetMax = Vector2.zero;
        var (plank, plankContent) = AdvicePlank(tutGo.transform);
        //two columns inside the plank: the hint, a gutter, then Next
        var next = RaisedButton("NextButton", plankContent, ButtonColour.Green, "Next  >", new Vector2(1f, 0.5f), Vector2.zero, TutorialNextFace, primary: true);
        SetPivotKeepingPosition((RectTransform)next.transform, new Vector2(1f, 0.5f), Vector2.zero);
        var hintBox = UiObject("HintBox", plankContent).GetComponent<RectTransform>();
        Stretch(hintBox, Vector2.zero, new Vector2(-(TutorialNextFace.x + ColumnGutter), 0f));
        var hintText = TextIn("Hint", hintBox, "", TextRole.Body);
        //skip the whole lesson: hangs under the plank's right end, out of the way of the slingshot
        var skipAll = RaisedButton("SkipTutorialButton", tutGo.transform, ButtonColour.Terracotta, "Skip tutorial", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(320f, 76f), labelSize: 32f);
        SetPivotKeepingPosition((RectTransform)skipAll.transform, new Vector2(1f, 1f), new Vector2(AdvicePlankSize.x * 0.5f, AdvicePlankTop - AdvicePlankSize.y - 12f));
        //the pointing hand lives in the world so it can hover next to hogs and hens
        DestroyAllNamed("TutorialPointer");
        SpriteSheetImporter.ImportSingle("Assets/Art/UI/Pointer.png", 800f, new Vector2(0.17f, 0.15f));
        var ptrGo = new GameObject("TutorialPointer");
        ptrGo.transform.localScale = Vector3.one * 1.3f;
        var ptr = ptrGo.AddComponent<SpriteRenderer>();
        ptr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/Pointer.png");
        ptr.sortingOrder = 20;
        ptr.enabled = false;
        var tut = tutGo.AddComponent<TutorialHints>();
        var tso = new SerializedObject(tut);
        tso.FindProperty("panel").objectReferenceValue = plank;
        tso.FindProperty("label").objectReferenceValue = hintText;
        tso.FindProperty("nextButton").objectReferenceValue = next;
        tso.FindProperty("nextLabel").objectReferenceValue = ButtonLabelOf(next);
        tso.FindProperty("skipTutorialButton").objectReferenceValue = skipAll;
        tso.FindProperty("pointer").objectReferenceValue = ptr;
        tso.ApplyModifiedPropertiesWithoutUndo();
        var steps = tso.FindProperty("steps");
        CheckTextFits(hintText, Enumerable.Range(0, steps.arraySize).Select(i => steps.GetArrayElementAtIndex(i).FindPropertyRelative("text").stringValue));
        CheckTextFits(ButtonLabelOf(next), new[] { "Got it" });

        AddButtonSounds(canvas.transform);

        //factory: every HogType needs its prefab
        var factory = Object.FindFirstObjectByType<HogFactory>();
        if (factory != null)
        {
            var fso = new SerializedObject(factory);
            var cat = fso.FindProperty("catalogue");
            var wanted = new (HogType type, string prefab)[]
            {
                (HogType.Neutral, "Hedgehog_01"), (HogType.Exploding, "ExplodingHedgehog_01"), (HogType.Cluster, "ClusterHedgehog_01"),
            };
            foreach (var (type, prefabName) in wanted)
            {
                bool found = false;
                for (int i = 0; i < cat.arraySize; i++)
                    if (cat.GetArrayElementAtIndex(i).FindPropertyRelative("type").enumValueIndex == (int)type) { found = true; break; }
                if (found) continue;
                int idx = cat.arraySize;
                cat.InsertArrayElementAtIndex(idx);
                var e = cat.GetArrayElementAtIndex(idx);
                e.FindPropertyRelative("type").enumValueIndex = (int)type;
                e.FindPropertyRelative("prefab").objectReferenceValue = LoadOrThrow<GameObject>($"{PrefabDir}/{prefabName}.prefab").GetComponent<Hog>();
            }
            fso.ApplyModifiedPropertiesWithoutUndo();
        }

        //game manager
        var gmGo = GameObject.Find("GameManager");
        if (gmGo == null) gmGo = new GameObject("GameManager");
        var gm = gmGo.GetComponent<GameManager>();
        if (gm == null) gm = gmGo.AddComponent<GameManager>();
        var gso = new SerializedObject(gm);
        gso.FindProperty("stock").objectReferenceValue = stock;
        gso.FindProperty("thrower").objectReferenceValue = thrower;
        gso.FindProperty("resultWindow").objectReferenceValue = rw;
        gso.FindProperty("fallbackLevel").objectReferenceValue = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{LevelDir}/Level_01.asset");
        gso.ApplyModifiedPropertiesWithoutUndo();

        //boss levels open with the camera on the boss
        var intro = gmGo.GetComponent<BossIntro>();
        if (intro == null) intro = gmGo.AddComponent<BossIntro>();
        var iso = new SerializedObject(intro);
        iso.FindProperty("grabber").objectReferenceValue = Object.FindFirstObjectByType<Grabber>();
        iso.FindProperty("fitter").objectReferenceValue = fitter;
        iso.ApplyModifiedPropertiesWithoutUndo();

        //level card: the level's title and one idea on the advice plank until the first press. the tutorial keeps
        //the plank for its hints, so the two never share the slot at the same time
        DestroyAllNamed("LevelCard");
        var cardGo = UiObject("LevelCard", safe);
        var cardRt = Rect(cardGo, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        cardRt.offsetMin = Vector2.zero; cardRt.offsetMax = Vector2.zero;
        var (cardPlank, cardContent) = AdvicePlank(cardGo.transform);
        var titleBox = UiObject("TitleBox", cardContent).GetComponent<RectTransform>();
        titleBox.anchorMin = new Vector2(0f, 1f); titleBox.anchorMax = Vector2.one; titleBox.pivot = new Vector2(0.5f, 1f);
        titleBox.anchoredPosition = Vector2.zero; titleBox.sizeDelta = new Vector2(0f, AdviceTitleHeight);
        var cardTitle = TextIn("Title", titleBox, "", TextRole.AdviceTitle);
        var blurbBox = UiObject("BlurbBox", cardContent).GetComponent<RectTransform>();
        Stretch(blurbBox, Vector2.zero, new Vector2(0f, -(AdviceTitleHeight + 6f)));
        var cardBlurb = TextIn("Blurb", blurbBox, "", TextRole.Body);
        var levels = LevelCatalogue.Load();
        if (levels == null) throw new MissingReferenceException("BuildGameSceneUI: no LevelCatalogue to check the level cards against");
        var cardLevels = Enumerable.Range(0, levels.Count).Select(levels.Get).Where(l => !l.isTutorial).ToList();
        CheckTextFits(cardTitle, cardLevels.Select(l => l.title));
        CheckTextFits(cardBlurb, cardLevels.Select(l => l.blurb));
        var card = cardGo.AddComponent<LevelCard>();
        var cso = new SerializedObject(card);
        cso.FindProperty("panel").objectReferenceValue = cardPlank;
        cso.FindProperty("titleLabel").objectReferenceValue = cardTitle;
        cso.FindProperty("blurbLabel").objectReferenceValue = cardBlurb;
        cso.FindProperty("bossIntro").objectReferenceValue = intro;
        cso.ApplyModifiedPropertiesWithoutUndo();

        EnsureEventSystem();
        ThrowIfLabelsOverflow("GameScene");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("ContentBuilder: GameScene UI built");        EnsureEventSystem();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("ContentBuilder: GameScene UI built");
    }

    // ---------------------------------------------------------------- StartMenu

    public static void BuildStartMenu()
    {
        FitProblems.Clear();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/StartMenu.unity", OpenSceneMode.Single);
        EnsureCamera();
        EnsureEventSystem();

        var oldCanvas = GameObject.Find("Canvas"); if (oldCanvas != null) Object.DestroyImmediate(oldCanvas);
        var canvas = MakeCanvas("Canvas");

        //the game's own backdrop, blurred garden
        var bg = LoadOrThrow<Sprite>("Assets/Art/Environment/Static/Background.png");
        var bgImg = Stretched("Background", canvas.transform, bg, Color.white);
        bgImg.preserveAspect = false;
        var fitter = bgImg.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = bg.rect.width / bg.rect.height;

        var safe = SafeRoot(canvas);
        var sign = ImageAt("TitleSign", safe, UiSprite("TitleSign"), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(1100f, 740f));
        sign.rectTransform.pivot = new Vector2(0.5f, 1f);
        //the board on the sign, between its ropes and the hedgehog carving
        var titleBox = UiObject("TitleBox", sign.transform);
        Rect(titleBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(800f, 300f));
        TextIn("Title", titleBox.GetComponent<RectTransform>(), "Over The\nHedgehog", TextRole.MenuTitle);

        //Play is the screen's main button; Reset progress is small and quiet, it wipes the save
        var play = RaisedButton("PlayButton", safe, ButtonColour.Green, "Play", new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(380f, 130f), primary: true, labelSize: 56f);
        var reset = RaisedButton("ResetButton", safe, ButtonColour.Terracotta, "Reset progress", new Vector2(0f, 0f), new Vector2(180f, 50f), new Vector2(300f, 64f), labelSize: 26f);

        AddButtonSounds(canvas.transform);
        var menu = canvas.gameObject.AddComponent<StartMenu>();
        var so = new SerializedObject(menu);
        so.FindProperty("sign").objectReferenceValue = sign.rectTransform;
        so.FindProperty("playButton").objectReferenceValue = play;
        so.FindProperty("resetProgressButton").objectReferenceValue = reset;
        so.ApplyModifiedPropertiesWithoutUndo();

        ThrowIfLabelsOverflow("StartMenu");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("ContentBuilder: StartMenu built");
    }

    // ---------------------------------------------------------------- LevelMap

    //the map painting's size in pixels, and the stepping stones on it, in pixels from its top-left
    static readonly Vector2 MapPaintingSize = new Vector2(1536f, 1024f);
    static readonly Vector2[] Stones =
    {
        new Vector2(790, 870), new Vector2(580, 770), new Vector2(530, 630),
        new Vector2(640, 515), new Vector2(765, 435), new Vector2(825, 355),
    };
    //the painting is never drawn smaller than this many canvas units per painting pixel: the stones are close, and
    //below it a pot group covers its neighbour (the AD's sizing, 2026-12-08: 1.8x the 16:9 cover scale of 1.25)
    const float MapMinPixelScale = 2.25f;
    const float NodePotSize = 110f;

    static GameObject BuildLevelNodePrefab()
    {
        string path = $"{PrefabDir}/UI/LevelNode.prefab";
        EnsureFolder($"{PrefabDir}/UI");

        var go = new GameObject("LevelNode", typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        Rect(go, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(NodePotSize, NodePotSize));
        var pot = go.AddComponent<Image>();
        pot.sprite = UiSprite("LevelNode");
        pot.preserveAspect = true;
        var btn = go.AddComponent<Button>();
        //the pot grows and sinks as a whole; LevelNodeUI dulls locked pots itself
        btn.transition = Selectable.Transition.None;
        go.AddComponent<TapFeel>();

        var numberBox = UiObject("NumberBox", go.transform);
        Rect(numberBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -16f), new Vector2(100f, 60f));
        var number = TextIn("Number", numberBox.GetComponent<RectTransform>(), "1", TextRole.NodeNumber);
        //the best score on its own small tag under the daisies
        const float scoreTagScale = 128f / 48f;
        var bestTag = PieceImage("BestTag", go.transform, UiPiece.ScoreTag, scoreTagScale);
        Rect(bestTag.gameObject, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, -58f), new Vector2(130f, 48f));
        ShadowBehind(bestTag.rectTransform, UiPiece.ScoreTagShadow, scoreTagScale, 3f);
        var bestT = TextIn("Best", TextArea("Area", bestTag.rectTransform, UiPiece.ScoreTag, scoreTagScale), "0", TextRole.MapScore);
        CheckTextFits(bestT, new[] { $"{99999:N0}" });
        //inside the pot's top-right corner so it never reaches a neighbouring pot
        var badge = ImageAt("BossBadge", go.transform, UiSprite("Star"), new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(40f, 40f));
        //three daisies in a row just under the pot rim
        var nodeDaisy = DaisySprites();
        var nodeStars = new Image[LevelProgress.MaxStars];
        for (int i = 0; i < LevelProgress.MaxStars; i++)
            nodeStars[i] = ImageAt($"Star_{i + 1}", go.transform, nodeDaisy.earned, new Vector2(0.5f, 0f), new Vector2((i - 1) * 34f, -16f), new Vector2(28f, 28f));

        AddButtonSounds(go.transform);
        var node = go.AddComponent<LevelNodeUI>();
        var so = new SerializedObject(node);
        so.FindProperty("button").objectReferenceValue = btn;
        so.FindProperty("pot").objectReferenceValue = pot;
        so.FindProperty("unlockedSprite").objectReferenceValue = UiSprite("LevelNode");
        so.FindProperty("lockedSprite").objectReferenceValue = UiSprite("LevelNode_Locked");
        so.FindProperty("numberLabel").objectReferenceValue = number;
        so.FindProperty("bestTag").objectReferenceValue = bestTag.gameObject;
        so.FindProperty("bestLabel").objectReferenceValue = bestT;
        so.FindProperty("bossBadge").objectReferenceValue = badge.gameObject;
        var nodeStarsProp = so.FindProperty("stars");
        nodeStarsProp.arraySize = LevelProgress.MaxStars;
        for (int i = 0; i < LevelProgress.MaxStars; i++) nodeStarsProp.GetArrayElementAtIndex(i).objectReferenceValue = nodeStars[i];
        so.FindProperty("earnedSprite").objectReferenceValue = nodeDaisy.earned;
        so.FindProperty("unearnedSprite").objectReferenceValue = nodeDaisy.unearned;
        so.ApplyModifiedPropertiesWithoutUndo();

        return SavePrefab(go, path);
    }

    public static void BuildLevelMap()
    {
        FitProblems.Clear();
        string path = "Assets/Scenes/LevelMap.unity";
        Scene scene;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
        {
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects()) Object.DestroyImmediate(root);
        }
        else
        {
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, path);
        }

        EnsureCamera();
        EnsureEventSystem();
        var nodePrefab = BuildLevelNodePrefab();

        var canvas = MakeCanvas("Canvas");
        var mapSprite = UiSprite("LevelMap_Bg");

        //the painting is a scroll view's content, drawn bigger than the screen so the stones sit far enough apart;
        //the player drags it around. the view covers the whole canvas
        var scrollGo = UiObject("MapScroll", canvas.transform);
        var scrollRt = Rect(scrollGo, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        scrollRt.offsetMin = Vector2.zero; scrollRt.offsetMax = Vector2.zero;
        scrollGo.AddComponent<RectMask2D>();
        var scroll = scrollGo.AddComponent<ScrollRect>();
        var mapGo = UiObject("Map", scrollRt);
        var map = mapGo.AddComponent<Image>();
        map.sprite = mapSprite;
        map.preserveAspect = false;
        map.raycastTarget = true; //drags anywhere on the painting scroll it
        if (mapSprite.rect.size != MapPaintingSize)
            throw new System.InvalidOperationException($"BuildLevelMap: the map painting is {mapSprite.rect.size}, the stones are placed for {MapPaintingSize}");
        //ScrollCover checks its scale when enabled, so the painting stays off until it is set
        mapGo.SetActive(false);
        var cover = mapGo.AddComponent<ScrollCover>();
        var coverSo = new SerializedObject(cover);
        coverSo.FindProperty("minPixelScale").floatValue = MapMinPixelScale;
        coverSo.ApplyModifiedPropertiesWithoutUndo();
        mapGo.SetActive(true);
        scroll.viewport = scrollRt;
        scroll.content = map.rectTransform;
        scroll.horizontal = true;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.scrollSensitivity = 40f; //mouse wheel: about a stone per notch

        //anchors sit on the stones as fractions of the painting so they follow it at any screen size
        var anchors = new RectTransform[Stones.Length];
        for (int i = 0; i < Stones.Length; i++)
        {
            var a = UiObject($"Stone_{i + 1}", map.transform);
            var frac = new Vector2(Stones[i].x / MapPaintingSize.x, 1f - Stones[i].y / MapPaintingSize.y);
            anchors[i] = Rect(a, frac, frac, new Vector2(0f, 40f), new Vector2(10f, 10f));
        }

        var safe = SafeRoot(canvas);
        var back = RaisedButton("BackButton", safe, ButtonColour.Terracotta, "<  Menu", new Vector2(0f, 1f), new Vector2(155f, -70f), new Vector2(250f, 76f));
        //heading on its own little parchment so it reads over the busy painting
        var (_, _, headContent) = ParchmentPanel("HeadingPlank", safe, new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(650f, 120f), 4f);
        TextIn("Heading", headContent, "Pick a level", TextRole.ScreenHeading);

        var hogSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/SpriteSheets/Idle.png");
        var marker = ImageAt("HedgehogMarker", canvas.transform, hogSprite, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 110f));

        AddButtonSounds(canvas.transform);
        var ui = canvas.gameObject.AddComponent<LevelMapUI>();
        var so = new SerializedObject(ui);
        var arr = so.FindProperty("nodeAnchors");
        arr.arraySize = anchors.Length;
        for (int i = 0; i < anchors.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = anchors[i];
        so.FindProperty("nodePrefab").objectReferenceValue = nodePrefab.GetComponent<LevelNodeUI>();
        so.FindProperty("backButton").objectReferenceValue = back;
        so.FindProperty("hedgehogMarker").objectReferenceValue = marker.rectTransform;
        so.FindProperty("scroll").objectReferenceValue = scroll;
        so.ApplyModifiedPropertiesWithoutUndo();

        ThrowIfLabelsOverflow("LevelMap");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("ContentBuilder: LevelMap built");
    }

    public static void SetBuildScenes()
    {
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene("Assets/Scenes/StartMenu.unity", true),
            new EditorBuildSettingsScene("Assets/Scenes/LevelMap.unity", true),
            new EditorBuildSettingsScene("Assets/Scenes/GameScene.unity", true),
        };
        Debug.Log("ContentBuilder: build scenes set");
    }

    [MenuItem("Over The Hedgehog/Build/Everything")]
    public static void BuildAll()
    {
        BuildSoundBank();
        BuildVfx();
        BuildHogPrefabs();
        BuildEnemyPrefabs();
        ReplaceEnemiesInBlockSets();
        //BuildBlockSets() is deliberately not here: the generated sets can be hand-tuned after a build and a
        //rebuild would throw that away. run it on its own if a set really needs regenerating. every set, hand-placed
        //or generated, must still rest on its supports
        VerifyBlockSets();
        SkinBlockSets();
        BuildLevels();
        ImportUiPieces();
        BuildStartMenu();
        BuildLevelMap();
        BuildGameSceneUI();
        SetBuildScenes();
    }
}
