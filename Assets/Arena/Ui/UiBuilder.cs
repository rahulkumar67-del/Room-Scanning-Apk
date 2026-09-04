using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arena.Ui
{
    /// <summary>
    /// Code-first UI construction against <see cref="ArenaTheme"/>.
    ///
    /// The screens are built here rather than dragged together in the Editor for the same
    /// reason the scenes are: a layout defined in C# is reviewable in a diff, rebuilt with
    /// one command, and cannot silently lose a reference. It also means the design tokens
    /// are genuinely enforced, because there is no inspector field to type a stray colour
    /// into.
    ///
    /// Everything returns the RectTransform so callers can compose without hunting for
    /// components.
    /// </summary>
    public static class UiBuilder
    {
        static TMP_FontAsset _font;

        /// <summary>
        /// The default TMP font. Cached because Resources.Load on every label is slow
        /// enough to show up when a screen has thirty of them.
        /// </summary>
        public static TMP_FontAsset Font
        {
            get
            {
                if (_font != null) return _font;
                _font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
                if (_font == null)
                    Debug.LogError(
                        "[Arena] TextMeshPro font asset missing. Run Tools/import-tmp.sh - " +
                        "without it every label renders blank.");
                return _font;
            }
        }

        // ---- Roots -------------------------------------------------------------

        /// <summary>A full-screen overlay canvas. Used by the desktop simulator.</summary>
        public static Canvas ScreenCanvas(string name, Transform parent, int sortOrder = 0)
        {
            var go = NewUi(name, parent);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            // Match height: a HUD anchored to the vertical is stable across aspect ratios.
            scaler.matchWidthOrHeight = 1f;

            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        /// <summary>
        /// A panel floating in the room. Used on the headset, where a screen-space
        /// overlay would be locked to the face and is genuinely uncomfortable to read.
        /// </summary>
        public static Canvas WorldCanvas(
            string name, Transform parent, Vector2 sizeMetres, float pixelsPerMetre = 720f)
        {
            var go = NewUi(name, parent);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var rt = (RectTransform)go.transform;
            rt.sizeDelta = sizeMetres * pixelsPerMetre;
            rt.localScale = Vector3.one / pixelsPerMetre;

            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        /// <summary>
        /// Makes a world-space canvas draw over the room instead of being occluded by it.
        ///
        /// A world canvas is a quad in the scene, so a wall in front of it clips it - and
        /// in a room barely bigger than the player, the menu is always partly inside a
        /// wall. A menu is a surface the player is reading, not an object in the room, so
        /// it should be legible regardless of where they happen to be standing.
        ///
        /// Applies to both UI images and TextMeshPro, which use different shaders and
        /// different property names for the same depth test.
        /// </summary>
        public static void MakeDrawOnTop(Canvas canvas, int sortingOrder = 100)
        {
            if (canvas == null) return;
            canvas.sortingOrder = sortingOrder;

            foreach (var g in canvas.GetComponentsInChildren<MaskableGraphic>(includeInactive: true))
            {
                // Instanced, not shared: writing to the shared material would put every
                // canvas in the project on top, including the HUD behind real furniture.
                var mat = new Material(g.materialForRendering);

                // Property names rather than cached ids: TMP moved ShaderUtilities.
                // ID_ZTestMode between versions, and a missing shader property is a
                // silent no-op rather than an error, so the safe form is the literal.
                const int always = (int)UnityEngine.Rendering.CompareFunction.Always;

                if (mat.HasProperty("_ZTestMode")) mat.SetFloat("_ZTestMode", always);
                if (mat.HasProperty("unity_GUIZTestMode")) mat.SetInt("unity_GUIZTestMode", always);

                g.material = mat;
            }
        }

        // ---- Primitives --------------------------------------------------------

        public static RectTransform Panel(string name, Transform parent, Color colour)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = colour;
            return rt;
        }

        /// <summary>A hairline rule. Structure without boxing everything in.</summary>
        public static RectTransform Rule(string name, Transform parent, Color colour, float thickness = ArenaTheme.HairlineThickness)
        {
            var rt = Panel(name, parent, colour);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = thickness;
            le.preferredHeight = thickness;
            le.flexibleHeight = 0f;
            return rt;
        }

        public static TextMeshProUGUI Text(
            string name,
            Transform parent,
            string content,
            float size,
            Color colour,
            FontWeight weight = FontWeight.Regular,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft,
            float tracking = 0f)
        {
            var rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = Font;
            t.text = content;
            t.fontSize = size;
            t.color = colour;
            t.alignment = align;
            t.characterSpacing = tracking;
            t.fontWeight = weight;
            t.enableWordWrapping = true;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>
        /// A small-caps tracked label. The workhorse of the whole design - it is what
        /// makes a row of numbers read as a considered readout rather than debug output.
        /// </summary>
        public static TextMeshProUGUI Label(string name, Transform parent, string content, Color? colour = null)
        {
            var t = Text(name, parent, content.ToUpperInvariant(), ArenaTheme.SizeLabel,
                colour ?? ArenaTheme.InkMuted, FontWeight.SemiBold,
                tracking: ArenaTheme.TrackingLabel);
            t.enableWordWrapping = false;
            return t;
        }

        // ---- Layout ------------------------------------------------------------

        public static VerticalLayoutGroup Column(
            RectTransform rt, float spacing = ArenaTheme.Space2, RectOffset padding = null)
        {
            var g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = padding ?? new RectOffset(0, 0, 0, 0);
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;
            return g;
        }

        public static HorizontalLayoutGroup Row(
            RectTransform rt, float spacing = ArenaTheme.Space2, RectOffset padding = null)
        {
            var g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = padding ?? new RectOffset(0, 0, 0, 0);
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = false;
            return g;
        }

        public static ContentSizeFitter FitHeight(RectTransform rt)
        {
            var f = rt.gameObject.AddComponent<ContentSizeFitter>();
            f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return f;
        }

        // ---- Composites --------------------------------------------------------

        /// <summary>
        /// A labelled statistic. Label above in small caps, value below in a large
        /// tabular figure - the pairing that makes a readout scannable at a glance.
        /// </summary>
        public static TextMeshProUGUI StatTile(
            Transform parent, string label, string value, Color valueColour, float valueSize = ArenaTheme.SizeTitle)
        {
            var tile = NewRect("Stat_" + label, parent);
            Column(tile, ArenaTheme.Space1 * 0.5f);
            FitHeight(tile);

            Label("Label", tile, label);
            var v = Text("Value", tile, ArenaTheme.Figures(value), valueSize, valueColour, FontWeight.Bold);
            v.enableWordWrapping = false;
            return v;
        }

        /// <summary>
        /// A segmented bar. Used for health, where discrete segments communicate the
        /// ratchet - you can see the segment you have permanently lost.
        /// </summary>
        public static Image[] SegmentBar(Transform parent, int segments, float height = 14f)
        {
            var bar = NewRect("SegmentBar", parent);
            Row(bar, ArenaTheme.Space1 * 0.5f);

            var le = bar.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;

            var images = new Image[segments];
            for (int i = 0; i < segments; i++)
            {
                var seg = Panel("Seg" + i, bar, ArenaTheme.SurfaceSunken);
                var sle = seg.gameObject.AddComponent<LayoutElement>();
                sle.flexibleWidth = 1f;
                sle.minHeight = height;
                images[i] = seg.GetComponent<Image>();
            }
            return images;
        }

        /// <summary>
        /// A selectable option. Not a conventional button: in VR a large, flat, clearly
        /// selected block reads far better than a rounded pill with a hover state.
        /// </summary>
        public static OptionChip Chip(Transform parent, string title, string subtitle)
        {
            var root = Panel("Chip_" + title, parent, ArenaTheme.SurfaceRaised);
            Column(root, ArenaTheme.Space1,
                new RectOffset((int)ArenaTheme.Space3, (int)ArenaTheme.Space3,
                               (int)ArenaTheme.Space2, (int)ArenaTheme.Space2));
            FitHeight(root);

            var le = root.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;

            var titleText = Text("Title", root, title, ArenaTheme.SizeHeading,
                ArenaTheme.Ink, FontWeight.Bold, tracking: 4f);
            titleText.enableWordWrapping = false;

            var subText = Text("Sub", root, subtitle, ArenaTheme.SizeMicro, ArenaTheme.InkFaint);

            return new OptionChip
            {
                Root = root,
                Background = root.GetComponent<Image>(),
                Title = titleText,
                Subtitle = subText,
            };
        }

        // ---- Plumbing ----------------------------------------------------------

        static GameObject NewUi(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = NewUi(name, parent);
            return (RectTransform)go.transform;
        }

        /// <summary>Stretches a rect to fill its parent, with an optional inset.</summary>
        public static RectTransform Fill(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        /// <summary>Anchors a rect to one corner or edge of its parent.</summary>
        public static RectTransform Anchor(
            RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            return rt;
        }
    }

    /// <summary>A selectable option and the pieces needed to restyle it when chosen.</summary>
    public sealed class OptionChip
    {
        public RectTransform Root;
        public Image Background;
        public TextMeshProUGUI Title;
        public TextMeshProUGUI Subtitle;

        /// <summary>
        /// Selection is shown with a filled accent block and darkened text, not an
        /// outline. Outlines vanish against a bright passthrough background.
        /// </summary>
        public void SetSelected(bool selected, Color accent)
        {
            Background.color = selected ? accent : ArenaTheme.SurfaceRaised;
            Title.color = selected ? ArenaTheme.SurfaceSunken : ArenaTheme.Ink;
            Subtitle.color = selected
                ? ArenaTheme.SurfaceSunken.WithAlpha(0.75f)
                : ArenaTheme.InkFaint;
        }
    }
}
