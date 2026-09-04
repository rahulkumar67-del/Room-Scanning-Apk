using UnityEngine;

namespace Arena.Ui
{
    /// <summary>
    /// The design system: one place where every colour, size and rhythm is decided.
    ///
    /// Two constraints shape all of it. First, this is drawn over passthrough - over
    /// someone's actual living room, whose lighting and colour we do not control - so the
    /// palette is near-black panels with high-contrast text and exactly one accent.
    /// Anything mid-tone or busy disappears against a beige sofa. Second, VR text is read
    /// at a metre and a half through lenses, so the type scale starts larger than a screen
    /// UI would and leans on weight and letter-spacing rather than size for hierarchy.
    ///
    /// Everything is expressed as tokens rather than literals at the call site, which is
    /// what keeps twelve screens looking like one product.
    /// </summary>
    public static class ArenaTheme
    {
        // ---- Colour ------------------------------------------------------------
        //
        // A near-neutral dark ramp, one cool accent, and three semantic colours.
        // Restraint is deliberate: a HUD with five hues reads as a toy.

        /// <summary>Panel background. Nearly opaque so text stays legible over any room.</summary>
        public static readonly Color Surface = new Color32(0x11, 0x14, 0x18, 0xFF);
        /// <summary>Raised block inside a panel - stat tiles, selected rows.</summary>
        public static readonly Color SurfaceRaised = new Color32(0x1A, 0x1F, 0x25, 0xFF);
        /// <summary>Sunken well - progress tracks, empty segments.</summary>
        public static readonly Color SurfaceSunken = new Color32(0x0A, 0x0C, 0x0F, 0xFF);

        /// <summary>Primary text. Off-white, never pure white - pure white glares in a headset.</summary>
        public static readonly Color Ink = new Color32(0xED, 0xEF, 0xF2, 0xFF);
        /// <summary>Secondary text: labels, units, supporting copy.</summary>
        public static readonly Color InkMuted = new Color32(0x93, 0x9C, 0xA8, 0xFF);
        /// <summary>Tertiary: hints, disabled states.</summary>
        public static readonly Color InkFaint = new Color32(0x5A, 0x63, 0x6E, 0xFF);

        /// <summary>Hairline rules. Structure without drawing boxes around everything.</summary>
        public static readonly Color Rule = new Color32(0x2B, 0x32, 0x3B, 0xFF);
        public static readonly Color RuleStrong = new Color32(0x3E, 0x47, 0x52, 0xFF);

        /// <summary>The one accent. Used for focus, the selected option, and the cover cue.</summary>
        public static readonly Color Accent = new Color32(0x4C, 0xC9, 0xE8, 0xFF);
        public static readonly Color AccentDim = new Color32(0x1B, 0x3D, 0x47, 0xFF);

        /// <summary>Danger: health loss, blocked rooms, the Hard setting.</summary>
        public static readonly Color Alert = new Color32(0xFF, 0x5C, 0x7A, 0xFF);
        public static readonly Color AlertDim = new Color32(0x3A, 0x18, 0x22, 0xFF);

        /// <summary>Positive: supply, revive, a room that passed.</summary>
        public static readonly Color Good = new Color32(0x53, 0xD9, 0x8A, 0xFF);
        public static readonly Color GoodDim = new Color32(0x15, 0x33, 0x24, 0xFF);

        /// <summary>Caution: warnings that do not block, ammunition running low.</summary>
        public static readonly Color Warn = new Color32(0xE8, 0xB4, 0x4C, 0xFF);

        // ---- Type --------------------------------------------------------------
        //
        // A modular scale, roughly 1.33. Sizes are in canvas units; the canvas is scaled
        // once per surface so the same numbers work on a screen and on a world panel.

        public const float SizeDisplay = 86f;   // the title, once per screen
        public const float SizeTitle = 48f;     // section headings
        public const float SizeHeading = 32f;   // card headings
        public const float SizeBody = 24f;      // running text
        public const float SizeLabel = 18f;     // small-caps labels
        public const float SizeMicro = 14f;     // units, hints

        /// <summary>
        /// Small-caps labels get wide tracking. This single detail does more for a
        /// designed feel than any amount of colour.
        /// </summary>
        public const float TrackingLabel = 14f;
        public const float TrackingDisplay = -2f;

        /// <summary>
        /// Tabular figures, so a counter does not jitter as its digits change. Prefer
        /// <see cref="Figures"/> over pasting the raw tag: an unclosed mspace runs on into
        /// whatever follows and spaces out the unit suffix too.
        /// </summary>
        public const string MonoTag = "<mspace=0.62em>";
        const string MonoClose = "</mspace>";

        /// <summary>A number in tabular figures, with the run properly closed.</summary>
        public static string Figures(object value) => MonoTag + value + MonoClose;

        /// <summary>
        /// A number with a smaller unit after it - "16.8 m²". The unit deliberately sits
        /// outside the tabular run and at 60%, so it reads as an annotation rather than
        /// competing with the figure.
        /// </summary>
        public static string Figures(object value, string unit) =>
            MonoTag + value + MonoClose + " <size=66%>" + unit + "</size>";

        // ---- Rhythm ------------------------------------------------------------
        //
        // An 8-unit spacing scale. Every gap and pad is a multiple, which is what makes
        // a layout feel deliberate rather than nudged.

        public const float Space1 = 8f;
        public const float Space2 = 16f;
        public const float Space3 = 24f;
        public const float Space4 = 32f;
        public const float Space5 = 48f;
        public const float Space6 = 64f;
        public const float Space7 = 96f;

        public const float HairlineThickness = 2f;
        public const float PanelPadding = Space5;

        // ---- Motion ------------------------------------------------------------

        /// <summary>Quick enough to feel responsive, slow enough to be seen.</summary>
        public const float FadeFast = 0.12f;
        public const float FadeNormal = 0.22f;
        /// <summary>How long an event toast lingers before fading.</summary>
        public const float ToastDuration = 1.6f;

        // ---- Helpers -----------------------------------------------------------

        public static Color WithAlpha(this Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>Colour for a health value, so the bar itself communicates urgency.</summary>
        public static Color HealthColour(float fraction) =>
            fraction > 0.6f ? Good :
            fraction > 0.3f ? Warn : Alert;

        /// <summary>Colour for an ammunition count, on the same principle.</summary>
        public static Color AmmoColour(int rounds) =>
            rounds > 6 ? Ink :
            rounds > 2 ? Warn : Alert;
    }
}
