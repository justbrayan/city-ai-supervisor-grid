// Shared IMGUI design system (approved Stage 1 proposal, 2026-12-02): light rounded panels, Inter type (13 / 12 / 11 px,
// regular + semibold), Tabler outline icons (icon font, 16 px), 30 px buttons with 8 px radius and one primary per panel,
// hover / pressed / selected / disabled states, short fades when a panel opens. Every size goes through Px() so the UI keeps
// its proportions and stays sharp at any resolution: fonts are rendered at the scaled pixel size, never stretched by a matrix.
// Colours: neutral greys + one accent; status colours (clear / busy / alert) and company colours stay as in the Grid.
// Assets (Resources/UI): Inter (SIL OFL 1.1) and Tabler Icons webfont (MIT); licences next to them.
using System.Collections.Generic;
using UnityEngine;

namespace STP.Unity
{
    public static class Ui
    {
        // ---- palette ----
        // the active theme's colours (light by default; Theme(true) switches to the dark Protocol Grid palette while it draws)
        public static Color PanelC, SurfaceC, HoverC, PressC, BorderC, TextC, MutedC, FaintC, Accent, AccentDark, AccentPress, AccentTint, Alert, AlertTint, AlertBorder, Busy, Ok, PressOn;
        // rich-text colours readable on the active panel colour
        public static string TextHex, MutedHex, AccentHex, AlertHex, BusyHex, OkHex;
        public static bool IsDark { get; private set; }
        static void Palette(bool dark)
        {
            IsDark = dark;
            if (!dark)
            {
                PanelC = Hex(0xFFFFFF); SurfaceC = Hex(0xF4F5F7); HoverC = Hex(0xE9ECF0); PressC = Hex(0xDDE1E6); BorderC = Hex(0xE3E6EA);
                TextC = Hex(0x1F2937); MutedC = Hex(0x6B7280); FaintC = Hex(0x9CA3AF); Accent = Hex(0x1F6FEB); AccentDark = Hex(0x1A5FD0); AccentPress = Hex(0x164FB0);
                AccentTint = Hex(0xE8F0FE); PressOn = Hex(0xD2E3FC); Alert = Hex(0xD93025); AlertTint = Hex(0xFCE8E6); AlertBorder = Hex(0xF3B8B2); Busy = Hex(0xF9AB00); Ok = Hex(0x188038);
                TextHex = "#1F2937"; MutedHex = "#6B7280"; AccentHex = "#1F6FEB"; AlertHex = "#D93025"; BusyHex = "#B06000"; OkHex = "#188038";
            }
            else
            {   // dark map interface (Protocol Grid): near-black panels, light text, the same accent family brightened for contrast
                PanelC = Hex(0x1C1D21); SurfaceC = Hex(0x2A2C31); HoverC = Hex(0x34363C); PressC = Hex(0x3E4047); BorderC = Hex(0x33353B);
                TextC = Hex(0xECEDEF); MutedC = Hex(0xA3A7AF); FaintC = Hex(0x7D828B); Accent = Hex(0x2F7CF6); AccentDark = Hex(0x3D88FA); AccentPress = Hex(0x2468D6);
                AccentTint = Hex(0x1D3354); PressOn = Hex(0x24406A); Alert = Hex(0xFF6B5E); AlertTint = Hex(0x3D2220); AlertBorder = Hex(0x6B302B); Busy = Hex(0xFFC53D); Ok = Hex(0x4CC38A);
                TextHex = "#ECEDEF"; MutedHex = "#A3A7AF"; AccentHex = "#6EA8FF"; AlertHex = "#FF7B6E"; BusyHex = "#FFC53D"; OkHex = "#4CC38A";
            }
        }
        static Ui() { Palette(false); }

        /// <summary>Tabler outline icon code points (tabler-icons webfont 3.19).</summary>
        public static class I
        {
            public const string Robot = "", Map = "", Grid = "", Sandbox = "", Console = "", Keyboard = "", Close = "",
                Play = "", Pause = "", Walk = "", Eye = "", Compass = "", Alert = "", Tool = "", Help = "",
                Hold = "", Route = "", Refresh = "", History = "", Escalate = "", Assist = "", ChevronDown = "",
                ChevronRight = "", Check = "", Dot = "", Plus = "", Minus = "", Settings = "", Store = "",
                People = "", Bolt = "", Flask = "", Car = "", Signal = "", NoLink = "", Clock = "", Pin = "",
                Flag = "", FirstPerson = "", Analytics = "";
        }

        public static float S { get; private set; } = 1;
        public static int Px(float v) => Mathf.RoundToInt(v * S);
        public static float Pf(float v) => v * S;

        public static Font Regular, Semi, Icons;
        public static GUIStyle Panel, Card, AlertCard, Surface, H1, H2, Body, Small, Muted, Faint, Btn, BtnPrimary, BtnOn, BtnGhost, BtnDanger, Tab, TabOn,
            Pill, Icon, IconBtn, IconBtnOn, SectionHead, Field, Tip;
        sealed class Set { public GUIStyle Panel, Card, AlertCard, Surface, H1, H2, Body, Small, Muted, Faint, Btn, BtnPrimary, BtnOn, BtnGhost, BtnDanger, Tab, TabOn, SectionHead, Tip; }
        static Set lightSet, darkSet;

        /// <summary>Switch the shared styles and colours to the dark (Protocol Grid) or light theme. Call Theme(true) at the top of
        /// a dark panel's OnGUI and Theme(false) before it returns, so every other panel keeps the light theme.</summary>
        public static void Theme(bool dark)
        {
            if (lightSet == null || dark == IsDark) return;
            Palette(dark); var t = dark ? darkSet : lightSet;
            Panel = t.Panel; Card = t.Card; AlertCard = t.AlertCard; Surface = t.Surface; H1 = t.H1; H2 = t.H2; Body = t.Body; Small = t.Small; Muted = t.Muted; Faint = t.Faint;
            Btn = t.Btn; BtnPrimary = t.BtnPrimary; BtnOn = t.BtnOn; BtnGhost = t.BtnGhost; BtnDanger = t.BtnDanger; Tab = t.Tab; TabOn = t.TabOn; SectionHead = t.SectionHead; Tip = t.Tip;
        }
        static float builtFor = -1;

        static Color Hex(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        /// <summary>Build (or rebuild after a resolution change) every style. Call at the top of OnGUI.</summary>
        public static void Ensure()
        {
            if (Panel != null && scrollTrack == null) builtFor = -1;
            float s = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 800f), 0.85f, 2.5f);
            s = Mathf.Round(s * 20) / 20f;
            if (Panel != null && Mathf.Approximately(s, builtFor)) return;
            S = s; builtFor = s;
            if (Regular == null)
            {
                Regular = Resources.Load<Font>("UI/Inter-Regular"); Semi = Resources.Load<Font>("UI/Inter-SemiBold"); Icons = Resources.Load<Font>("UI/tabler-icons");
                if (Regular == null) Regular = GUI.skin.font; if (Semi == null) Semi = Regular;
            }
            int r = Px(8);
            darkSet = MakeSet(true); lightSet = MakeSet(false); IsDark = true; Theme(false);
            // (light theme from here on: the HUD's own controls)
            // pill radius + shadow must stay under half its 34 px height
            Pill = Box(Rounded(PanelC, BorderC, Px(10), true), Px(14), Px(6)); Pill.font = Regular; Pill.fontSize = Px(13); Pill.normal.textColor = TextC; Pill.richText = true; Pill.alignment = TextAnchor.MiddleLeft;
            Icon = new GUIStyle { font = Icons, fontSize = Px(16), alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow }; Icon.normal.textColor = TextC;
            IconBtn = Button(PanelC, SurfaceC, HoverC, TextC, BorderC); IconBtn.font = Icons; IconBtn.fontSize = Px(17); IconBtn.padding = new RectOffset(0, 0, 0, 0); IconBtn.fixedHeight = Px(34); IconBtn.fixedWidth = Px(34);
            IconBtn.normal.background = Rounded(PanelC, BorderC, Px(8), true);
            IconBtnOn = Button(AccentTint, AccentTint, Hex(0xD2E3FC), Accent, Hex(0xC6DAFB)); IconBtnOn.font = Icons; IconBtnOn.fontSize = Px(17); IconBtnOn.padding = new RectOffset(0, 0, 0, 0); IconBtnOn.fixedHeight = Px(34); IconBtnOn.fixedWidth = Px(34);
            Field = new GUIStyle(GUI.skin.textField) { font = Regular, fontSize = Px(12), padding = new RectOffset(Px(8), Px(8), Px(6), Px(6)), fixedHeight = Px(30) };
            Field.normal.background = Rounded(PanelC, BorderC, Px(6), false); Field.focused.background = Rounded(PanelC, Accent, Px(6), false); Field.hover.background = Field.normal.background;
            Field.normal.textColor = Field.focused.textColor = Field.hover.textColor = TextC;
            scrollTrack = Rounded(SurfaceC, SurfaceC, 4, false); scrollThumb = Rounded(Hex(0xC9CED6), Hex(0xC9CED6), 4, false); scrollThumbHover = Rounded(Hex(0xAEB4BE), Hex(0xAEB4BE), 4, false);
            sliderTrack = Line(Hex(0xDDE1E6), Px(16), Mathf.Max(4, Px(5))); sliderThumb = Rounded(Accent, Color.white, Px(8), false);
        }
        static Texture2D scrollTrack, scrollThumb, scrollThumbHover, sliderTrack, sliderThumb;

        static Set MakeSet(bool dark)
        {
            Palette(dark); int r = Px(8); var t = new Set();
            t.Panel = Box(Rounded(PanelC, BorderC, r, true), Px(14), Px(12));
            t.Card = Box(Rounded(PanelC, BorderC, r, false), Px(10), Px(8));
            t.AlertCard = Box(Rounded(dark ? AlertTint : PanelC, AlertBorder, r, false), Px(10), Px(8));
            t.Surface = Box(Rounded(SurfaceC, SurfaceC, r, false), Px(10), Px(8));
            t.Body = Text(Regular, 13, TextC); t.Small = Text(Regular, 12, TextC); t.Muted = Text(Regular, 11, MutedC); t.Faint = Text(Regular, 11, FaintC);
            t.H1 = Text(Semi, 15, TextC); t.H2 = Text(Semi, 13, TextC);
            t.SectionHead = Text(Semi, 11, MutedC); t.SectionHead.wordWrap = false;
            t.Tip = Text(Regular, 12, TextC); t.Tip.wordWrap = false;
            t.Btn = Button(SurfaceC, HoverC, PressC, TextC, BorderC); t.BtnOn = Button(AccentTint, AccentTint, PressOn, dark ? Hex(0x8AB8FF) : Accent, PressOn); t.BtnOn.font = Semi;
            t.BtnPrimary = Button(Accent, AccentDark, AccentPress, Color.white, Accent); t.BtnPrimary.font = Semi;
            t.BtnGhost = Button(new Color(PanelC.r, PanelC.g, PanelC.b, 0), SurfaceC, HoverC, TextC, new Color(PanelC.r, PanelC.g, PanelC.b, 0));
            t.BtnDanger = Button(AlertTint, dark ? Hex(0x4D2926) : Hex(0xFAD2CF), dark ? Hex(0x5A302C) : Hex(0xF6BCB7), Alert, dark ? AlertBorder : Hex(0xF6BCB7)); t.BtnDanger.font = Semi;
            t.Tab = Button(new Color(PanelC.r, PanelC.g, PanelC.b, 0), SurfaceC, HoverC, MutedC, new Color(PanelC.r, PanelC.g, PanelC.b, 0)); t.Tab.fixedHeight = Px(28); t.Tab.fontSize = Px(12);
            t.TabOn = Button(AccentTint, AccentTint, AccentTint, dark ? Hex(0x8AB8FF) : Accent, AccentTint); t.TabOn.fixedHeight = Px(28); t.TabOn.fontSize = Px(12); t.TabOn.font = Semi;
            return t;
        }

        /// <summary>Light, thin scrollbars and accent sliders in the active skin (IMGUI looks up "…thumb" styles by name, so the
        /// skin's own styles are restyled). Call after Ensure() in every OnGUI that shows scroll views or sliders.</summary>
        public static void Skin()
        {
            var k = GUI.skin; int w = Px(8);
            var vs = k.verticalScrollbar; vs.normal.background = scrollTrack; vs.fixedWidth = w; vs.border = new RectOffset(4, 4, 4, 4); vs.margin = new RectOffset(Px(4), 0, 0, 0); vs.padding = new RectOffset(0, 0, 0, 0);
            var vt = k.verticalScrollbarThumb; vt.normal.background = scrollThumb; vt.hover.background = vt.active.background = scrollThumbHover; vt.fixedWidth = w; vt.border = new RectOffset(4, 4, 4, 4);
            k.verticalScrollbarUpButton.fixedHeight = 0; k.verticalScrollbarDownButton.fixedHeight = 0;
            // track: a 16 px tall strip with the thin line drawn in its middle, so the round 16 px thumb sits centred on it
            var hs = k.horizontalSlider; hs.normal.background = sliderTrack; hs.fixedHeight = Px(16); hs.border = new RectOffset(3, 3, 0, 0); hs.margin = new RectOffset(Px(4), Px(4), Px(4), Px(8)); hs.padding = new RectOffset(0, 0, 0, 0); hs.overflow = new RectOffset(0, 0, 0, 0);
            var ht = k.horizontalSliderThumb; ht.normal.background = ht.hover.background = ht.active.background = sliderThumb; ht.fixedWidth = Px(16); ht.fixedHeight = Px(16); ht.overflow = new RectOffset(0, 0, 0, 0); ht.border = new RectOffset(0, 0, 0, 0); ht.margin = new RectOffset(0, 0, 0, 0);
        }

        static GUIStyle Text(Font f, int size, Color c)
        {
            var st = new GUIStyle { font = f, fontSize = Px(size), wordWrap = true, richText = true, padding = new RectOffset(0, 0, Px(2), Px(2)), margin = new RectOffset(0, 0, Px(1), Px(1)) };
            st.normal.textColor = c; return st;
        }
        static GUIStyle Box(Texture2D bg, int px, int py)
        {
            int r = bg.width / 2 - 1;
            var st = new GUIStyle { padding = new RectOffset(px, px, py, py), border = new RectOffset(r, r, r, r), margin = new RectOffset(0, 0, Px(3), Px(3)) };
            st.normal.background = bg; return st;
        }
        static GUIStyle Button(Color n, Color h, Color a, Color txt, Color border)
        {
            int r = Px(8);
            var st = new GUIStyle { font = Regular, fontSize = Px(12), alignment = TextAnchor.MiddleCenter, fixedHeight = Px(30), richText = true, clipping = TextClipping.Clip,
                padding = new RectOffset(Px(10), Px(10), 0, 0), margin = new RectOffset(Px(2), Px(2), Px(2), Px(2)), border = new RectOffset(r, r, r, r) };
            st.normal.background = Rounded(n, border, r, false); st.hover.background = Rounded(h, border, r, false); st.active.background = Rounded(a, border, r, false);
            st.onNormal.background = st.normal.background; st.onHover.background = st.hover.background; st.onActive.background = st.active.background;
            st.normal.textColor = st.hover.textColor = st.active.textColor = st.onNormal.textColor = st.onHover.textColor = st.onActive.textColor = txt;
            return st;
        }

        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        /// <summary>Anti-aliased rounded rectangle with a 1 px border (9-sliced by the style border); optional soft shadow below.</summary>
        static Texture2D Rounded(Color fill, Color border, int radius, bool shadow)
        {
            radius = Mathf.Max(3, radius);
            string key = fill + "|" + border + "|" + radius + "|" + shadow;
            Texture2D t; if (texCache.TryGetValue(key, out t) && t != null) return t;
            int sh = shadow ? Mathf.Max(2, radius / 3) : 0, n = radius * 2 + 2 + sh * 2;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            float lo = sh + 0.5f, hi = n - sh - 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    float d = Sd(fx, fy, lo, lo, hi - lo, hi - lo, radius);   // signed distance to the panel edge (<0 inside)
                    Color c = new Color(0, 0, 0, 0);
                    if (shadow) { float ds = Sd(fx, fy + sh * 0.6f, lo, lo, hi - lo, hi - lo, radius); float a = Mathf.Clamp01(1 - (ds + sh) / (sh * 2f)) * 0.10f; c = new Color(0.07f, 0.09f, 0.15f, a); }
                    float cover = Mathf.Clamp01(0.5f - d), inner = Mathf.Clamp01(0.5f - (d + 1));
                    var body = Color.Lerp(border, fill, inner); body.a = Mathf.Lerp(border.a, fill.a, inner);
                    px[y * n + x] = Over(c, body, cover);
                }
            t.SetPixels(px); t.Apply(); texCache[key] = t; return t;
        }
        /// <summary>Transparent strip <paramref name="h"/> px tall with a rounded line <paramref name="t"/> px thick across its middle.</summary>
        static Texture2D Line(Color c, int h, int t)
        {
            int n = 8; var tex = new Texture2D(n, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            float y0 = (h - t) / 2f, y1 = y0 + t;
            for (int y = 0; y < h; y++) for (int x = 0; x < n; x++)
                { float cy = y + 0.5f, cover = Mathf.Clamp01(Mathf.Min(cy - y0 + 0.5f, y1 - cy + 0.5f)); var col = c; col.a = cover; tex.SetPixel(x, y, col); }
            tex.Apply(); return tex;
        }
        /// <summary>A label that lines up with 30 px buttons on the same row.</summary>
        public static void Inline(string text, float width)
        {
            var st = new GUIStyle(Small) { alignment = TextAnchor.MiddleLeft, fixedHeight = Px(30), wordWrap = false, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, Px(2), Px(2)) };
            GUILayout.Label(text, st, GUILayout.Width(width));
        }

        static float Sd(float x, float y, float x0, float y0, float w, float h, float r)
        {
            float cx = Mathf.Clamp(x, x0 + r, x0 + w - r), cy = Mathf.Clamp(y, y0 + r, y0 + h - r);
            return Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) - r;
        }
        static Color Over(Color under, Color top, float cover)
        {
            float a = top.a * cover, outA = a + under.a * (1 - a); if (outA < 1e-5f) return new Color(0, 0, 0, 0);
            var c = (top * a + under * under.a * (1 - a)) / outA; c.a = outA; return c;
        }

        // ---------------- widgets ----------------
        static readonly GUIContent tmp = new GUIContent();

        /// <summary>Button with a leading icon (icon and text centred together). Disabled when GUI.enabled is false (dimmed).</summary>
        public static bool Button(string icon, string text, GUIStyle st, params GUILayoutOption[] opts)
        {
            tmp.text = text; tmp.tooltip = null;
            var size = st.CalcSize(tmp); float iw = icon != null ? Pf(16) + Pf(6) : 0;
            var r = GUILayoutUtility.GetRect(size.x + iw, st.fixedHeight > 0 ? st.fixedHeight : size.y, st, opts);
            return ButtonAt(r, icon, text, st);
        }
        public static bool ButtonAt(Rect r, string icon, string text, GUIStyle st, string tooltip = null)
        {
            bool hit = GUI.Button(r, GUIContent.none, st); Hover(r, tooltip);
            if (Event.current.type == EventType.Repaint)
            {
                tmp.text = text; var ts = st.CalcSize(tmp); float tw = ts.x - st.padding.horizontal, iw = icon != null ? Pf(16) : 0, gap = icon != null && text.Length > 0 ? Pf(6) : 0;
                float total = iw + gap + tw, x0 = st.alignment == TextAnchor.MiddleLeft ? r.x + st.padding.left : r.center.x - total / 2;
                var col = GUI.enabled ? st.normal.textColor : FaintC; var old = GUI.contentColor;
                if (icon != null) { Icon.normal.textColor = col; GUI.Label(new Rect(x0, r.y, iw, r.height), icon, Icon); }
                var ls = new GUIStyle(st) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0), clipping = TextClipping.Clip };
                ls.normal.background = null; ls.normal.textColor = col;
                GUI.Label(new Rect(x0 + iw + gap, r.y, Mathf.Max(0, r.xMax - (x0 + iw + gap) - st.padding.right / 2f), r.height), text, ls);
                GUI.contentColor = old;
            }
            return hit;
        }

        /// <summary>Icon-only square button with a tooltip.</summary>
        public static bool IconButton(Rect r, string icon, bool on, string tip)
        {
            Hover(r, tip); return GUI.Button(r, new GUIContent(icon), on ? IconBtnOn : IconBtn);
        }

        /// <summary>On / off switch with a label (track turns accent when on).</summary>
        public static bool Toggle(bool v, string label, params GUILayoutOption[] opts)
        {
            tmp.text = label; float h = Pf(26);
            var o2 = new GUILayoutOption[opts.Length + 1]; opts.CopyTo(o2, 0); o2[opts.Length] = GUILayout.Height(h);   // reserve the full row height (no overlap with the line above)
            var r = GUILayoutUtility.GetRect(new GUIContent(label), new GUIStyle(Small) { wordWrap = false }, o2);
            var track = new Rect(r.x, r.y + (r.height - Pf(16)) / 2, Pf(28), Pf(16));
            bool hit = GUI.Button(r, GUIContent.none, GUIStyle.none);
            if (Event.current.type == EventType.Repaint)
            {
                var on = GUI.enabled ? (v ? Accent : Hex(0xC9CED6)) : Hex(0xE3E6EA);
                GUI.DrawTexture(track, Rounded(on, on, Px(8), false), ScaleMode.StretchToFill);
                var knob = new Rect(v ? track.xMax - Pf(14) : track.x + Pf(2), track.y + Pf(2), Pf(12), Pf(12));
                GUI.DrawTexture(knob, Rounded(Color.white, Color.white, Px(6), false), ScaleMode.StretchToFill);
                var ls = new GUIStyle(Small) { wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0), fixedHeight = r.height }; if (!GUI.enabled) ls.normal.textColor = FaintC;
                GUI.Label(new Rect(track.xMax + Pf(8), r.y, r.width - Pf(36), r.height), label, ls);
            }
            return hit ? !v : v;
        }

        /// <summary>Row of tabs; returns the selected index.</summary>
        public static int Tabs(int sel, params string[] names)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < names.Length; i++) if (GUILayout.Button(names[i], i == sel ? TabOn : Tab)) sel = i;
            GUILayout.EndHorizontal();
            return sel;
        }

        /// <summary>Panel title row with an icon, a title and a close button. Returns true when close was pressed.</summary>
        public static bool Header(string icon, string title, string sub = null)
        {
            GUILayout.BeginHorizontal();
            var r = GUILayoutUtility.GetRect(Pf(20), Pf(24), GUILayout.Width(Pf(20)));
            Icon.normal.textColor = TextC; GUI.Label(r, icon, Icon);
            GUILayout.Space(Pf(4)); GUILayout.Label(title, H1, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            bool close = GUILayout.Button(new GUIContent(I.Close, "Close"), new GUIStyle(BtnGhost) { font = Icons, fontSize = Px(16), padding = new RectOffset(0, 0, 0, 0) }, GUILayout.Width(Pf(28)), GUILayout.Height(Pf(28)));
            GUILayout.EndHorizontal();
            if (sub != null) GUILayout.Label(sub, Muted);
            return close;
        }

        /// <summary>Small capitals section label with a thin rule.</summary>
        public static void Label(string text)
        {
            GUILayout.Space(Pf(6)); GUILayout.Label(text.ToUpperInvariant(), SectionHead);
        }

        /// <summary>Collapsible sub-section (chevron icon). Returns whether it is open.</summary>
        public static bool Fold(Dictionary<string, bool> state, string name, string hint = null)
        {
            bool o; state.TryGetValue(name, out o);
            var st = new GUIStyle(BtnGhost) { alignment = TextAnchor.MiddleLeft, font = Semi, padding = new RectOffset(Px(4), Px(4), 0, 0) };
            if (Button(o ? I.ChevronDown : I.ChevronRight, name + (hint != null && !o ? "   <color=" + MutedHex + ">" + hint + "</color>" : ""), st)) { o = !o; state[name] = o; }
            return o;
        }

        /// <summary>Coloured dot + text in one line (status).</summary>
        public static void Status(Color c, string text, GUIStyle st = null)
        {
            st = st ?? Small;
            GUILayout.BeginHorizontal();
            var r = GUILayoutUtility.GetRect(Pf(14), Pf(18), GUILayout.Width(Pf(14)));
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(new Rect(r.x + Pf(1), r.center.y - Pf(4), Pf(8), Pf(8)), Rounded(c, c, Px(4) < 3 ? 3 : Px(4), false));
            GUILayout.Label(text, st);
            GUILayout.EndHorizontal();
        }

        /// <summary>Filled rounded rectangle (dots, crosshair, swatches).</summary>
        public static void Fill(Rect r, Color c, int radius) { if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, Rounded(c, c, radius, false)); }

        /// <summary>Thin progress bar.</summary>
        public static void Progress(float k, Color c)
        {
            var r = GUILayoutUtility.GetRect(Pf(40), Pf(6), GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Rounded(SurfaceC, BorderC, 3, false)); var f = new Rect(r.x, r.y, r.width * Mathf.Clamp01(k), r.height);
            if (f.width > 2) GUI.DrawTexture(f, Rounded(c, c, 3, false));
        }

        // [2026-12-06 audit fix] IMGUI's GUI.tooltip could stay set after the mouse left the control (the Grid "Legend" tip then
        // followed the mouse over every panel). The tip is now taken only from the control under the mouse in this repaint.
        static string hoverTip;
        static void Hover(Rect r, string tip)
        {
            if (!string.IsNullOrEmpty(tip) && Event.current.type == EventType.Repaint && r.Contains(Event.current.mousePosition)) hoverTip = tip;
        }
        /// <summary>Hover tooltip drawn near the mouse, inside the screen.</summary>
        public static void DrawTooltip()
        {
            if (Event.current.type != EventType.Repaint) return;
            string tip = hoverTip; hoverTip = null;
            if (string.IsNullOrEmpty(tip)) return;
            var c = new GUIContent(tip); var sz = Tip.CalcSize(c); var m = Event.current.mousePosition;
            var r = new Rect(m.x + Pf(14), m.y + Pf(18), sz.x + Pf(16), sz.y + Pf(8));
            if (r.xMax > Screen.width - 4) r.x = Screen.width - 4 - r.width; if (r.yMax > Screen.height - 4) r.y = m.y - r.height - Pf(6);
            GUI.Box(r, GUIContent.none, Card); GUI.Label(new Rect(r.x + Pf(8), r.y + Pf(4), sz.x, sz.y), c, Tip);
        }

        // ---------------- transitions ----------------
        static readonly Dictionary<string, float> openedAt = new Dictionary<string, float>();
        /// <summary>Opacity for a panel that fades in over 0.15 s after it opens (unscaled time: works while paused).</summary>
        public static float FadeIn(string key, bool isOpen)
        {
            if (!isOpen) { openedAt.Remove(key); return 0; }
            float t0; if (!openedAt.TryGetValue(key, out t0)) { t0 = Time.unscaledTime; openedAt[key] = t0; }
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01((Time.unscaledTime - t0) / 0.15f));
        }
    }
}
