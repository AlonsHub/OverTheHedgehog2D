using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

//the UI kit of the redesign agreed with the Art Director (2026-12-08, Tools/ArtDirector/STYLE_GUIDE.md "UI redesign"):
//one table of sprites with their slice borders and text areas, one table of text styles, and the builders that put
//raised buttons, parchment panels, tags and labels together from them. the sprites are made by
//Tools/ArtDirector/ui_pieces.py; their borders and text areas live only here
public static partial class ContentBuilder
{
    // ---------------------------------------------------------------- pieces

    enum UiPiece
    {
        ButtonGreenFace, ButtonGreenBase, ButtonTerracottaFace, ButtonTerracottaBase, ButtonShadow,
        Panel, PanelShadow, HudTag, HudTagShadow, ScoreTag, ScoreTagShadow, Ribbon, IconHog, ShineBand,
    }

    //all in sprite pixels, Unity's order (left, bottom, right, top). border = the 9-slice margins that protect the
    //art; textArea = how far in from each edge text may start (inside the rope, clear of the caps). shadowPad = how
    //far a shadow sprite reaches past the shape it was blurred from
    readonly struct PieceSpec
    {
        public readonly string file;
        public readonly Vector4 border;
        public readonly Vector4 textArea;
        public readonly float shadowPad;

        public PieceSpec(string file, Vector4 border, Vector4 textArea = default, float shadowPad = 0f)
        {
            this.file = file; this.border = border; this.textArea = textArea; this.shadowPad = shadowPad;
        }
    }

    static readonly Dictionary<UiPiece, PieceSpec> Pieces = new Dictionary<UiPiece, PieceSpec>
    {
        //768x256 pills: only the rounded ends are protected, so the height must always be drawn at 256/scale
        [UiPiece.ButtonGreenFace] = new PieceSpec("Button_Green_Face", new Vector4(144, 0, 144, 0), new Vector4(144, 48, 144, 48)),
        [UiPiece.ButtonGreenBase] = new PieceSpec("Button_Green_Base", new Vector4(144, 0, 144, 0)),
        [UiPiece.ButtonTerracottaFace] = new PieceSpec("Button_Terracotta_Face", new Vector4(144, 0, 144, 0), new Vector4(144, 48, 144, 48)),
        [UiPiece.ButtonTerracottaBase] = new PieceSpec("Button_Terracotta_Base", new Vector4(144, 0, 144, 0)),
        [UiPiece.ButtonShadow] = new PieceSpec("Button_Shadow", new Vector4(174, 0, 174, 0), shadowPad: 30),
        //1024x768 rope frame round a parchment field; the rope is ~54 px, the leaves stay in the top-left corner
        [UiPiece.Panel] = new PieceSpec("Panel_Parchment", new Vector4(128, 148, 164, 128), new Vector4(88, 88, 88, 96)),
        [UiPiece.PanelShadow] = new PieceSpec("Panel_Shadow", new Vector4(200, 220, 236, 200), shadowPad: 72),
        //512x192 wooden tag, rim ~35 px
        [UiPiece.HudTag] = new PieceSpec("Hud_Tag", new Vector4(80, 80, 80, 80), new Vector4(48, 40, 48, 40)),
        [UiPiece.HudTagShadow] = new PieceSpec("Hud_Tag_Shadow", new Vector4(116, 116, 116, 116), shadowPad: 36),
        //384x128 thin cream marker
        [UiPiece.ScoreTag] = new PieceSpec("Map_ScoreTag", new Vector4(48, 32, 48, 32), new Vector4(56, 28, 56, 28)),
        [UiPiece.ScoreTagShadow] = new PieceSpec("Map_ScoreTag_Shadow", new Vector4(72, 56, 72, 56), shadowPad: 24),
        //768x192: folded tails in the ends, the front band runs x 159-607 over the top 160 px
        [UiPiece.Ribbon] = new PieceSpec("Ribbon_Record", new Vector4(284, 0, 284, 0), new Vector4(180, 52, 180, 20)),
        [UiPiece.IconHog] = new PieceSpec("Icon_Hog", Vector4.zero),
        [UiPiece.ShineBand] = new PieceSpec("Shine_Band", Vector4.zero),
    };

    const string UiArtDir = "Assets/Art/UI";

    static Sprite PieceSprite(UiPiece piece) => LoadOrThrow<Sprite>($"{UiArtDir}/{Pieces[piece].file}.png");

    //sets every piece's import settings and slice borders from the table
    [MenuItem("Over The Hedgehog/Build/UI Pieces")]
    public static void ImportUiPieces()
    {
        foreach (var spec in Pieces.Values)
            SpriteSheetImporter.ImportSingle($"{UiArtDir}/{spec.file}.png", 100f, fullRect: spec.border != Vector4.zero, border: spec.border);
        Debug.Log("ContentBuilder: UI pieces imported");
    }

    //a piece drawn at `scale` sprite pixels per reference pixel (sliced when it has borders)
    static Image PieceImage(string name, Transform parent, UiPiece piece, float scale)
    {
        var go = UiObject(name, parent);
        var img = go.AddComponent<Image>();
        img.sprite = PieceSprite(piece);
        img.raycastTarget = false;
        if (Pieces[piece].border != Vector4.zero)
        {
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = scale;
        }
        else img.preserveAspect = true;
        return img;
    }

    //a child that fills its parent less the piece's text area: the only place text or content goes
    static RectTransform TextArea(string name, RectTransform piece, UiPiece spec, float scale)
    {
        var area = Pieces[spec].textArea;
        if (area == Vector4.zero) throw new System.InvalidOperationException($"ContentBuilder: {spec} has no text area");
        var rt = UiObject(name, piece).GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(area.x, area.y) / scale;
        rt.offsetMax = -new Vector2(area.z, area.w) / scale;
        return rt;
    }

    static void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
    }

    // ---------------------------------------------------------------- shadows

    static readonly Color ShadowColor = new Color(0x3B / 255f, 0x23 / 255f, 0x14 / 255f, 0.25f);
    const float PanelShadowDrop = 10f;
    const float SmallShadowDrop = 5f;

    //a soft shadow behind `shape` (its sibling, drawn first): the blurred sprite reaches shadowPad past the shape
    static Image ShadowBehind(RectTransform shape, UiPiece shadow, float scale, float drop)
    {
        var img = PieceImage($"{shape.name}Shadow", shape.parent, shadow, scale);
        img.color = ShadowColor;
        var rt = img.rectTransform;
        rt.anchorMin = shape.anchorMin; rt.anchorMax = shape.anchorMax; rt.pivot = shape.pivot;
        //the shape's rect grown by pad on every side, whatever its pivot, then dropped
        float pad = Pieces[shadow].shadowPad / scale;
        rt.anchoredPosition = shape.anchoredPosition + (shape.pivot * 2f - Vector2.one) * pad + Vector2.down * drop;
        rt.sizeDelta = shape.sizeDelta + Vector2.one * pad * 2f;
        rt.SetSiblingIndex(shape.GetSiblingIndex());
        return img;
    }

    // ---------------------------------------------------------------- text

    enum TextRole { MenuTitle, ScreenHeading, PanelTitle, AdviceTitle, Body, ButtonLabel, HudNumber, Ribbon, MapScore, NodeNumber, ResultScore, ResultBest, ResultBonus }
    enum FontWeight { SemiBold, Bold }
    enum Underlay { None, Soft, Strong }

    readonly struct TextStyle
    {
        public readonly FontWeight weight;
        public readonly float size;
        public readonly Color top, bottom, outline;
        public readonly float outlineWidth;
        public readonly Underlay underlay;

        public TextStyle(FontWeight weight, float size, Color top, Color bottom, Color outline = default, float outlineWidth = 0f, Underlay underlay = Underlay.None)
        {
            this.weight = weight; this.size = size; this.top = top; this.bottom = bottom; this.outline = outline; this.outlineWidth = outlineWidth; this.underlay = underlay;
        }
    }

    static Color Hex(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xFF);

    //sizes at the 1080 reference height
    static readonly Dictionary<TextRole, TextStyle> TextStyles = new Dictionary<TextRole, TextStyle>
    {
        [TextRole.MenuTitle] = new TextStyle(FontWeight.Bold, 96, Hex(0xFFF4D8), Hex(0xEBCB8A), Hex(0x3B2314), 0.20f, Underlay.Strong),
        [TextRole.ScreenHeading] = new TextStyle(FontWeight.Bold, 48, Hex(0x704522), Hex(0x3B2314), Hex(0xF3E9D2), 0.04f, Underlay.Soft),
        [TextRole.PanelTitle] = new TextStyle(FontWeight.Bold, 56, Hex(0x704522), Hex(0x3B2314), Hex(0xF3E9D2), 0.04f, Underlay.Soft),
        [TextRole.AdviceTitle] = new TextStyle(FontWeight.Bold, 38, Hex(0x704522), Hex(0x3B2314), Hex(0xF3E9D2), 0.04f, Underlay.Soft),
        [TextRole.Body] = new TextStyle(FontWeight.SemiBold, 32, Hex(0x3B2314), Hex(0x3B2314)),
        [TextRole.ButtonLabel] = new TextStyle(FontWeight.Bold, 40, Hex(0xFFF8E7), Hex(0xF0D39A), Hex(0x3B2314), 0.16f, Underlay.Strong),
        [TextRole.HudNumber] = new TextStyle(FontWeight.Bold, 44, Hex(0x704522), Hex(0x3B2314)),
        [TextRole.Ribbon] = new TextStyle(FontWeight.Bold, 32, Hex(0xFFF8E7), Hex(0xF3E9D2), Hex(0x7A3020), 0.12f, Underlay.Strong),
        [TextRole.MapScore] = new TextStyle(FontWeight.SemiBold, 28, Hex(0x3B2314), Hex(0x3B2314)),
        [TextRole.NodeNumber] = new TextStyle(FontWeight.Bold, 44, Hex(0xFFF8E7), Hex(0xF0D39A), Hex(0x3B2314), 0.16f, Underlay.Strong),
        [TextRole.ResultScore] = new TextStyle(FontWeight.Bold, 48, Hex(0x704522), Hex(0x3B2314), Hex(0xF3E9D2), 0.04f, Underlay.Soft),
        [TextRole.ResultBest] = new TextStyle(FontWeight.SemiBold, 32, Hex(0x7A4A23), Hex(0x7A4A23)),
        [TextRole.ResultBonus] = new TextStyle(FontWeight.SemiBold, 30, Hex(0x3E7F1E), Hex(0x3E7F1E)),
    };

    //auto-fit is only a guardrail: a label may shrink to 90% of its size, never further (copy that still doesn't
    //fit gets a bigger box; TextFitGuard reports it)
    const float AutoFitFloor = 0.9f;

    const string FontDir = "Assets/Fonts";
    const string FontAssetDir = "Assets/Fonts/SDF";
    const int FontSampling = 72;
    const int FontPadding = 12;
    const int FontAtlasSize = 1024;
    //every character the UI writes; the atlases are static so nothing is added (or dirtied) at runtime
    const string FontCharacters = "…×•";
    const string SdfShader = "TextMeshPro/Distance Field";

    static TMP_FontAsset FontAsset(FontWeight weight)
    {
        string path = $"{FontAssetDir}/Fredoka-{weight} SDF.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (existing != null) return existing;

        EnsureFolder(FontAssetDir);
        var font = LoadOrThrow<Font>($"{FontDir}/Fredoka-{weight}.ttf");
        var asset = TMP_FontAsset.CreateFontAsset(font, FontSampling, FontPadding, GlyphRenderMode.SDFAA, FontAtlasSize, FontAtlasSize, AtlasPopulationMode.Dynamic, false);
        if (asset == null) throw new System.InvalidOperationException($"ContentBuilder: TextMeshPro could not make a font asset from Fredoka-{weight}");
        var chars = new StringBuilder();
        for (char c = ' '; c <= '~'; c++) chars.Append(c);
        chars.Append(FontCharacters);
        if (!asset.TryAddCharacters(chars.ToString(), out var missing))
            throw new System.InvalidOperationException($"ContentBuilder: Fredoka-{weight} is missing \"{missing}\"");
        asset.atlasPopulationMode = AtlasPopulationMode.Static;
        asset.name = $"Fredoka-{weight} SDF";
        AssetDatabase.CreateAsset(asset, path);
        asset.atlasTexture.name = $"{asset.name} Atlas";
        AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
        asset.material.name = $"{asset.name} Material";
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        AssetDatabase.SaveAssets();
        return asset;
    }

    //one material per text role, made (or refreshed) from the role's style
    static Material RoleMaterial(TextRole role)
    {
        var style = TextStyles[role];
        var font = FontAsset(style.weight);
        string path = $"{FontAssetDir}/Materials/Fredoka-{style.weight} {role}.mat";
        var shader = Shader.Find(SdfShader);
        if (shader == null) throw new MissingReferenceException($"ContentBuilder: no \"{SdfShader}\" shader (import TextMeshPro's essentials)");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            EnsureFolder($"{FontAssetDir}/Materials");
            mat = new Material(font.material);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        mat.CopyPropertiesFromMaterial(font.material);
        mat.shaderKeywords = new string[0];
        ShaderUtilities.GetShaderPropertyIDs();
        if (style.outlineWidth > 0f)
        {
            mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
            mat.SetColor(ShaderUtilities.ID_OutlineColor, style.outline);
            mat.SetFloat(ShaderUtilities.ID_OutlineWidth, style.outlineWidth);
        }
        else mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
        if (style.underlay != Underlay.None)
        {
            bool strong = style.underlay == Underlay.Strong;
            mat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0x3B / 255f, 0x23 / 255f, 0x14 / 255f, strong ? 0.45f : 0.20f));
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, strong ? -0.35f : -0.15f);
            mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, strong ? 0.25f : 0.20f);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    //a label in its role's style filling `box` (a text area or a row); sizeOverride is for the one-off sizes
    //the style sheet names (the menu's Play label)
    static TextMeshProUGUI TextIn(string name, RectTransform box, string text, TextRole role, TextAlignmentOptions align = TextAlignmentOptions.Center, float sizeOverride = 0f)
    {
        var go = UiObject(name, box);
        Stretch(go.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
        return StyledText(go, text, role, align, sizeOverride);
    }

    //a label that is itself one row of a vertical layout: its height is the row's, its width its own
    static TextMeshProUGUI TextRow(string name, Transform rows, string text, TextRole role, Vector2 size)
    {
        var go = UiObject(name, rows);
        Rect(go, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, size);
        go.AddComponent<LayoutElement>().preferredHeight = size.y;
        return StyledText(go, text, role, TextAlignmentOptions.Center, 0f);
    }

    static TextMeshProUGUI StyledText(GameObject go, string text, TextRole role, TextAlignmentOptions align, float sizeOverride)
    {
        var style = TextStyles[role];
        var t = go.AddComponent<TextMeshProUGUI>();
        t.font = FontAsset(style.weight);
        t.fontSharedMaterial = RoleMaterial(role);
        t.text = text;
        float size = sizeOverride > 0f ? sizeOverride : style.size;
        t.enableAutoSizing = true;
        t.fontSizeMax = size;
        t.fontSizeMin = size * AutoFitFloor;
        t.fontSize = size;
        t.color = Color.white;
        t.enableVertexGradient = true;
        t.colorGradient = new VertexGradient(style.top, style.top, style.bottom, style.bottom);
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        go.AddComponent<TextFitGuard>();
        return t;
    }

    //labels whose text changes at runtime are tried with every text they can show; collected per scene and thrown
    //together before the scene is saved
    static readonly List<string> FitProblems = new List<string>();

    static void CheckTextFits(TMP_Text label, IEnumerable<string> texts)
    {
        var keep = label.text;
        foreach (var text in texts)
        {
            label.text = text;
            label.ForceMeshUpdate(true, true);
            var problem = TextFitGuard.Problem(label);
            if (problem != null) FitProblems.Add(problem);
        }
        label.text = keep;
        label.ForceMeshUpdate(true, true);
    }

    //after a scene is built: every label must fit its box, the ones with fixed text and the ones tried above
    static void ThrowIfLabelsOverflow(string scene)
    {
        Canvas.ForceUpdateCanvases();
        foreach (var t in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            t.ForceMeshUpdate(true, true);
            var problem = TextFitGuard.Problem(t);
            if (problem != null) FitProblems.Add(problem);
        }
        if (FitProblems.Count == 0) return;
        var message = $"ContentBuilder: {scene} not saved, labels overflow their boxes (give them more room):\n" + string.Join("\n", FitProblems);
        FitProblems.Clear();
        throw new System.InvalidOperationException(message);
    }

    // ---------------------------------------------------------------- raised buttons

    enum ButtonColour { Green, Terracotta }

    //the face sits this much of its height above the base (the lip); a press leaves about 2% showing
    const float LipFraction = 0.12f;
    const float PressedLipFraction = 0.02f;
    const float FaceArtHeight = 256f;

    static readonly Color ShineTint = new Color(1f, 0xF4 / 255f, 0xD8 / 255f, 0.35f);
    const float ShineAngle = 20f;

    //a raised button whose FACE is faceSize; the button (its hit area) is the face plus the lip below it.
    //pivot and anchor as given; pos is the button's anchored position
    static Button RaisedButton(string name, Transform parent, ButtonColour colour, string label, Vector2 anchor, Vector2 pos, Vector2 faceSize,
        bool primary = false, float labelSize = 0f)
    {
        float scale = FaceArtHeight / faceSize.y;
        float lip = faceSize.y * LipFraction;
        var root = UiObject(name, parent);
        Rect(root, anchor, anchor, pos, new Vector2(faceSize.x, faceSize.y + lip));
        //the hit area: an invisible graphic over the whole button, so pressing never moves what can be pressed
        var hit = root.AddComponent<Image>();
        hit.color = Color.clear;
        var btn = root.AddComponent<Button>();
        btn.targetGraphic = hit;

        var body = UiObject("Body", root.transform).GetComponent<RectTransform>();
        Stretch(body, Vector2.zero, Vector2.zero);

        var baseImg = PieceImage("Base", body, colour == ButtonColour.Green ? UiPiece.ButtonGreenBase : UiPiece.ButtonTerracottaBase, scale);
        var baseRt = baseImg.rectTransform;
        baseRt.anchorMin = new Vector2(0f, 0f); baseRt.anchorMax = new Vector2(1f, 0f); baseRt.pivot = new Vector2(0.5f, 0f);
        baseRt.anchoredPosition = Vector2.zero; baseRt.sizeDelta = new Vector2(0f, faceSize.y);
        ShadowBehind(baseRt, UiPiece.ButtonShadow, scale, SmallShadowDrop);

        var faceImg = PieceImage("Face", body, colour == ButtonColour.Green ? UiPiece.ButtonGreenFace : UiPiece.ButtonTerracottaFace, scale);
        var faceRt = faceImg.rectTransform;
        faceRt.anchorMin = new Vector2(0f, 1f); faceRt.anchorMax = new Vector2(1f, 1f); faceRt.pivot = new Vector2(0.5f, 1f);
        faceRt.anchoredPosition = Vector2.zero; faceRt.sizeDelta = new Vector2(0f, faceSize.y);
        //the face clips the shine to its own shape
        faceImg.gameObject.AddComponent<Mask>().showMaskGraphic = true;

        var shine = PieceImage("Shine", faceRt, UiPiece.ShineBand, 1f);
        shine.preserveAspect = false;
        shine.color = ShineTint;
        Rect(shine.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(faceSize.y * 0.45f, faceSize.y * 1.6f));
        shine.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -ShineAngle);
        shine.gameObject.SetActive(false);

        var area = TextArea("LabelArea", faceRt, UiPiece.ButtonGreenFace, scale);
        TextIn("Label", area, label, TextRole.ButtonLabel, TextAlignmentOptions.Center, labelSize);

        //disabled: the hit graphic is clear, so the tint goes on the face
        btn.transition = Selectable.Transition.ColorTint;
        btn.targetGraphic = faceImg;
        var colors = btn.colors;
        colors.normalColor = colors.highlightedColor = colors.pressedColor = colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.7f, 0.7f, 0.7f, 0.85f);
        btn.colors = colors;

        var feel = root.AddComponent<ButtonFeel>();
        var so = new SerializedObject(feel);
        so.FindProperty("body").objectReferenceValue = body;
        so.FindProperty("face").objectReferenceValue = faceRt;
        so.FindProperty("faceGraphic").objectReferenceValue = faceImg;
        so.FindProperty("shine").objectReferenceValue = shine.rectTransform;
        so.FindProperty("pressTravel").floatValue = faceSize.y * (LipFraction - PressedLipFraction);
        so.FindProperty("primary").boolValue = primary;
        so.ApplyModifiedPropertiesWithoutUndo();
        return btn;
    }

    static TMP_Text ButtonLabelOf(Button button)
    {
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null) throw new MissingComponentException($"ContentBuilder: {button.name} has no label");
        return label;
    }

    // ---------------------------------------------------------------- panels and tags

    //a parchment panel at `scale` with its soft shadow: returns the panel's root (what windows animate) and the
    //text area everything inside goes into
    static (RectTransform root, Image frame, RectTransform content) ParchmentPanel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, float scale)
    {
        var root = UiObject(name, parent).GetComponent<RectTransform>();
        Rect(root.gameObject, anchor, anchor, pos, size);
        var frame = PieceImage("Frame", root, UiPiece.Panel, scale);
        Stretch(frame.rectTransform, Vector2.zero, Vector2.zero);
        var shadow = PieceImage("FrameShadow", root, UiPiece.PanelShadow, scale);
        shadow.color = ShadowColor;
        float pad = Pieces[UiPiece.PanelShadow].shadowPad / scale;
        Stretch(shadow.rectTransform, new Vector2(-pad, -pad - PanelShadowDrop), new Vector2(pad, pad - PanelShadowDrop));
        shadow.rectTransform.SetAsFirstSibling();
        var content = TextArea("Content", frame.rectTransform, UiPiece.Panel, scale);
        return (root, frame, content);
    }

    //a wooden HUD tag (with its shadow) at `scale`; returns the tag and its text area
    static (RectTransform tag, RectTransform area) HudTag(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, float scale)
    {
        var img = PieceImage(name, parent, UiPiece.HudTag, scale);
        var rt = img.rectTransform;
        Rect(img.gameObject, anchor, anchor, pos, size);
        rt.pivot = pivot;
        ShadowBehind(rt, UiPiece.HudTagShadow, scale, SmallShadowDrop);
        return (rt, TextArea("Area", rt, UiPiece.HudTag, scale));
    }
}
