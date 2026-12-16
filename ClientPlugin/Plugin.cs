using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Sandbox;
using Sandbox.Game.Gui;
using Sandbox.Game.GUI.HudViewers;
using Sandbox.Game.Screens.Helpers;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.FileSystem;
using VRage.Input;
using VRage.Plugins;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace ScriptsMenuRestyle
{
    // Script's Menu Restyle v6 (animations, slim scrollbar, block info window look): Glass sci-fi look for vanilla menus (petrol base, ice cyan accents),
    // white button text, frames that stay visible at low UI background opacity, tab / scrollbar / panel depth,
    // restyled production controls, block info, chat, GPS markers and a sci-fi font (Oxanium, same metrics as vanilla).
    // Layout and positions stay vanilla.
    public class Plugin : IPlugin
    {
        const string Tag = "ScriptsMenuRestyle: ";
        static readonly Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly ConcurrentDictionary<string, string> Cache = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        static readonly HashSet<string> Pulse = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<string> Breathe = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<string> Screens = new HashSet<string>(StringComparer.Ordinal);
        static readonly Dictionary<MyGuiCompositeTexture, int> CompKind = new Dictionary<MyGuiCompositeTexture, int>();
        const string NoHit = "\0";
        static string ovSlot, ovLine, ovBand, ovTL, ovBR, ovDots, ovSweep, ovChat;
        static string ovPx, ovShT, ovShB, ovShL, ovShR, ovPlate, ovTab, ovHolo, ovStatus;
        static string ovVGlow, ovDiamond, ovRing, ovScan, glassTex;
        static string fontWhite, fontShadow;
        static bool animOn = true;
        static readonly HashSet<string> Markers = new HashSet<string>(StringComparer.Ordinal);
        static string markerGps;
        static AccessTools.FieldRef<MyScrollbar, Vector2> fCaret;
        static AccessTools.FieldRef<MyScrollbar, float> fMax, fPage;
        static AccessTools.FieldRef<MyGuiControlBlockInfo, MyGuiControlPanel> fIntegrityBg;
        static bool sweepOn = true, fontOn = true, fontsRefreshed;
        static AccessTools.FieldRef<MyGuiControlGrid, Vector2I> fVisible;
        static AccessTools.FieldRef<MyGuiControlGrid, MyGuiStyleDefinition> fStyle;
        static AccessTools.FieldRef<MyHudControlChat, float> fFade;
        static AccessTools.FieldRef<MyGuiControlButton, Vector4> fTextColor;
        static AccessTools.FieldRef<MyGuiControlTabControl, Dictionary<int, MyGuiControlTabPage>> fPages;
        static AccessTools.FieldRef<MyScrollbar, MyGuiControlBase> fOwner;
        static AccessTools.FieldRef<MyScrollbar, Vector2> fBarPos;
        static Func<MyScrollbar, bool> canScroll;
        static readonly Color PET = new Color(46, 168, 186), PETHI = new Color(150, 226, 236), ICE = new Color(165, 230, 250), ICEHI = new Color(228, 250, 255);
        static readonly Vector4 TextWhite = new Vector4(0.93f, 0.98f, 1f, 1f), TextHover = new Vector4(0.62f, 0.92f, 1f, 1f);
        Harmony harmony;

        // Asset folder passed in by Pulsar (the <Asset Name="AssetFolder"> entry in ScriptsMenuRestyle.xml), called before Init
        static string assetFolder;
        public void LoadAssets(string folder) { assetFolder = folder; }

        public void Init(object gameInstance)
        {
            try
            {
                string root = FindRoot();
                if (root == null) { MyLog.Default.WriteLine(Tag + "texture folder not found, plugin inactive"); return; }
                foreach (string sub in new[] { "GUI", "HUD" })
                {
                    string dir = Path.Combine(root, "Textures", sub);
                    if (!Directory.Exists(dir)) continue;
                    foreach (string f in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext != ".dds" && ext != ".png") continue;
                        string rel = "Textures\\" + sub + "\\" + f.Substring(dir.Length).TrimStart('\\', '/').Replace('/', '\\');
                        Map[rel] = f;
                        string n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                        if (sub == "HUD") { if (n.StartsWith("marker_")) { Markers.Add(f); if (n == "marker_gps") markerGps = f; } continue; }
                        if (rel.IndexOf("\\Screens\\", StringComparison.OrdinalIgnoreCase) >= 0) Screens.Add(f);
                        else if (n.Contains("highlight") || n.Contains("focus")) Pulse.Add(f);
                        else if (n.Contains("active") || (n.Contains("checked") && !n.Contains("unchecked"))) Breathe.Add(f);
                    }
                }
                string ov = Path.Combine(root, "Textures", "Overlay");
                ovSlot = Ex(ov, "slot_filled.dds"); ovLine = Ex(ov, "hdr_line.dds"); ovBand = Ex(ov, "hdr_band.dds");
                ovTL = Ex(ov, "corner_tl.dds"); ovBR = Ex(ov, "corner_br.dds"); ovDots = Ex(ov, "dots3.dds");
                ovSweep = Ex(ov, "sweep.dds"); ovChat = Ex(ov, "chat_bg.dds");
                ovPx = Ex(ov, "px.dds"); ovShT = Ex(ov, "shadow_t.dds"); ovShB = Ex(ov, "shadow_b.dds"); ovShL = Ex(ov, "shadow_l.dds"); ovShR = Ex(ov, "shadow_r.dds");
                ovPlate = Ex(ov, "plate.dds"); ovTab = Ex(ov, "tab_sel.dds"); ovHolo = Ex(ov, "holo.dds"); ovStatus = Ex(ov, "status.dds");
                ovVGlow = Ex(ov, "vglow.dds"); ovDiamond = Ex(ov, "diamond.dds"); ovRing = Ex(ov, "ring.dds"); ovScan = Ex(ov, "scan.dds");
                Map.TryGetValue("Textures\\GUI\\Screens\\CenterGScreen.dds", out glassTex);
                fontWhite = Ex(Path.Combine(root, "Fonts", "white"), "FontDataPA.xml");
                fontShadow = Ex(Path.Combine(root, "Fonts", "white_shadow"), "FontDataPA.xml");
                string storage = Path.Combine(MyFileSystem.UserDataPath ?? "", "Storage");
                try { sweepOn = !File.Exists(Path.Combine(storage, "ScriptsMenuRestyle_NoSweep.txt")); } catch { }
                try { fontOn = !File.Exists(Path.Combine(storage, "ScriptsMenuRestyle_NoFont.txt")); } catch { }
                try { animOn = !File.Exists(Path.Combine(storage, "ScriptsMenuRestyle_NoAnim.txt")); } catch { }

                harmony = new Harmony("theScriptHD.ScriptsMenuRestyle");
                var m1 = AccessTools.Method(typeof(MyRenderProxy), "DrawSprite", new[] { typeof(string), typeof(RectangleF).MakeByRefType(), typeof(Rectangle?), typeof(Color), typeof(float), typeof(bool), typeof(bool), typeof(string), typeof(string), typeof(float) });
                var m2 = AccessTools.Method(typeof(MyRenderProxy), "DrawSpriteExt");
                if (m1 != null) harmony.Patch(m1, M(nameof(SpritePrefix)), M(nameof(SpritePostfix)));
                if (m2 != null) harmony.Patch(m2, M(nameof(SpriteExtPrefix)));

                int extras = 0;
                extras += Try("grid glow", () =>
                {
                    fVisible = AccessTools.FieldRefAccess<MyGuiControlGrid, Vector2I>("m_minMaxItemVisible");
                    fStyle = AccessTools.FieldRefAccess<MyGuiControlGrid, MyGuiStyleDefinition>("m_styleDef");
                    harmony.Patch(AccessTools.Method(typeof(MyGuiControlGrid), "DrawItemBackgrounds"), M(nameof(GridPrefix)), M(nameof(GridPostfix)));
                });
                extras += Try("control frames", () => harmony.Patch(AccessTools.Method(typeof(MyGuiControlBase), "DrawBackground"), null, M(nameof(BackgroundPostfix))));
                extras += Try("block info style", () => harmony.Patch(AccessTools.Method(typeof(MyGuiScreenHudSpace), "GetDefaultStyle"), null, M(nameof(BlockStylePostfix))));
                extras += Try("block info window", () =>
                {
                    try { fIntegrityBg = AccessTools.FieldRefAccess<MyGuiControlBlockInfo, MyGuiControlPanel>("m_integrityBackground"); } catch { }
                    harmony.Patch(AccessTools.Method(typeof(MyGuiControlBlockInfo), "Draw"), M(nameof(InfoPrefix)), M(nameof(InfoFramePostfix)));
                });
                extras += Try("context help window", () => harmony.Patch(AccessTools.Method(typeof(MyGuiControlContextHelp), "Draw"), M(nameof(InfoPrefix)), M(nameof(InfoFramePostfix))));
                extras += Try("chat colours", () => harmony.Patch(AccessTools.Method(typeof(MyHudChat), "AddChatItem"), M(nameof(ChatItemPrefix))));
                extras += Try("chat panel", () =>
                {
                    fFade = AccessTools.FieldRefAccess<MyHudControlChat, float>("m_fadeOut");
                    harmony.Patch(AccessTools.Method(typeof(MyHudControlChat), "Draw"), M(nameof(ChatDrawPrefix)));
                });
                extras += Try("button text", () =>
                {
                    MyGuiConstants.HIGHLIGHT_TEXT_COLOR = TextWhite;
                    fTextColor = AccessTools.FieldRefAccess<MyGuiControlButton, Vector4>("m_textColor");
                    harmony.Patch(AccessTools.Method(typeof(MyGuiControlButton), "RefreshInternals"), null, M(nameof(ButtonTextPostfix)));
                });
                extras += Try("lists", () => harmony.Patch(AccessTools.Method(typeof(MyGuiControlList), "Draw"), M(nameof(ListPrefix)), M(nameof(ListPostfix))));
                extras += Try("textbox", () => harmony.Patch(AccessTools.Method(typeof(MyGuiControlTextbox), "Draw"), null, M(nameof(TextboxPostfix))));
                extras += Try("tabs", () =>
                {
                    fPages = AccessTools.FieldRefAccess<MyGuiControlTabControl, Dictionary<int, MyGuiControlTabPage>>("m_pages");
                    harmony.Patch(AccessTools.Method(typeof(MyGuiControlTabControl), "Draw"), null, M(nameof(TabsPostfix)));
                });
                extras += Try("scrollbar", () =>
                {
                    fOwner = AccessTools.FieldRefAccess<MyScrollbar, MyGuiControlBase>("m_ownerControl");
                    fBarPos = AccessTools.FieldRefAccess<MyScrollbar, Vector2>("m_position");
                    canScroll = AccessTools.MethodDelegate<Func<MyScrollbar, bool>>(AccessTools.Method(typeof(MyScrollbar), "CanScroll"));
                    fCaret = AccessTools.FieldRefAccess<MyScrollbar, Vector2>("m_caretSize");
                    fMax = AccessTools.FieldRefAccess<MyScrollbar, float>("m_max");
                    fPage = AccessTools.FieldRefAccess<MyScrollbar, float>("m_page");
                    harmony.Patch(AccessTools.Method(typeof(MyVScrollbar), "Draw"), M(nameof(ScrollPrefix)));
                });
                if (fontOn && fontWhite != null)
                    extras += Try("font", () =>
                    {
                        harmony.Patch(AccessTools.Method(typeof(MyRenderProxy), "CreateFont"), M(nameof(CreateFontPrefix)));
                        harmony.Patch(AccessTools.Constructor(typeof(MyFont), new[] { typeof(string), typeof(int), typeof(bool) }), M(nameof(FontCtorPrefix)));
                    });
                ApplyBlockInfoColors();
                // vanilla sets the integrity colours again every time the HUD is created
                Try("hud colors", () => harmony.Patch(AccessTools.Method(typeof(MyGuiScreenHudSpace), "RecreateControls"), null, M(nameof(HudRecreatePostfix))));

                MyLog.Default.WriteLine(Tag + "v6 loaded " + Map.Count + " textures from " + root + ", extras " + extras + "/14"
                    + (fontOn ? "" : " (font off)") + (animOn ? "" : " (animations off)") + (m1 == null ? " (DrawSprite NOT found)" : "") + (m2 == null ? " (DrawSpriteExt NOT found)" : ""));
            }
            catch (Exception e) { MyLog.Default.WriteLine(Tag + "init failed " + e); }
        }

        static int Try(string what, Action a)
        {
            try { a(); return 1; }
            catch (Exception e) { MyLog.Default.WriteLine(Tag + what + " off: " + e.Message); return 0; }
        }
        static void ApplyBlockInfoColors()
        {
            try
            {
                MyGuiControlBlockInfo.CriticalIntegrityColor = new Vector4(1f, 0.43f, 0.37f, 1f);
                MyGuiControlBlockInfo.CriticalComponentColor = MyGuiControlBlockInfo.CriticalIntegrityColor * new Vector4(1f, 1f, 1f, 0.7f);
                MyGuiControlBlockInfo.OwnershipIntegrityColor = new Vector4(0.65f, 0.9f, 0.98f, 1f);
            }
            catch { }
        }
        static void HudRecreatePostfix() { ApplyBlockInfoColors(); }
        static HarmonyMethod M(string name) => new HarmonyMethod(typeof(Plugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
        static string Ex(string dir, string f) { string p = Path.Combine(dir, f); return File.Exists(p) ? p : null; }

        // Textures and fonts come only from the asset folder Pulsar passes to LoadAssets
        static string FindRoot()
        {
            if (!string.IsNullOrEmpty(assetFolder) && Directory.Exists(Path.Combine(assetFolder, "Textures", "GUI")))
                return Path.GetFullPath(assetFolder);
            return null;
        }

        // ---------------- font: vanilla white / white_shadow PA font -> Oxanium atlas with identical metrics
        static string FontSwap(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            string p = path.Replace('/', '\\');
            if (p.EndsWith("Fonts\\white\\FontDataPA.xml", StringComparison.OrdinalIgnoreCase)) return fontWhite ?? path;
            if (p.EndsWith("Fonts\\white_shadow\\FontDataPA.xml", StringComparison.OrdinalIgnoreCase)) return fontShadow ?? path;
            return path;
        }
        static void CreateFontPrefix(ref string fontPath) { fontPath = FontSwap(fontPath); }
        static void FontCtorPrefix(ref string fontFilePath) { fontFilePath = FontSwap(fontFilePath); }

        static int fontTries, frames;
        public void Update()
        {
            if (fontsRefreshed || !fontOn || fontWhite == null || harmony == null) return;
            if (++frames % 60 != 0) return;
            try
            {
                if (VRage.Game.MyDefinitionManagerBase.Static == null) return;
                MyGuiManager.InitFonts();
                fontsRefreshed = true;
                MyLog.Default.WriteLine(Tag + "fonts refreshed (Oxanium)");
            }
            catch (Exception e)
            {
                if (++fontTries >= 3) { fontsRefreshed = true; MyLog.Default.WriteLine(Tag + "font refresh failed: " + e.Message); }
            }
        }

        // ---------------- helpers
        static float Seconds => MyGuiManager.TotalTimeInMilliseconds * 0.001f;
        static Color A(float a) => new Color(new Vector4(Math.Max(0f, Math.Min(1f, a))));   // premultiplied white * a
        static Color Tint(Color c, float a) { a = Math.Max(0f, Math.Min(1f, a)); return new Color(c.R / 255f * a, c.G / 255f * a, c.B / 255f * a, a); }

        static float bkCache = 0.8f, bkTime = -10f;
        // vanilla "UI background opacity" setting (0..1)
        static float Bk
        {
            get
            {
                float t = Seconds;
                if (t - bkTime > 0.5f || t < bkTime)
                {
                    bkTime = t;
                    try { bkCache = MathHelper.Clamp(MySandboxGame.Config?.UIBkOpacity ?? 0.8f, 0.05f, 1f); } catch { }
                }
                return bkCache;
            }
        }
        // frames / lines keep full strength even when the glass is very transparent
        static float FrameAlpha(float bgAlpha) => Math.Min(1f, bgAlpha / Bk);

        static string Lookup(string texture)
        {
            string hit;
            if (!Cache.TryGetValue(texture, out hit))
            {
                hit = Resolve(texture) ?? NoHit;
                if (Cache.Count < 20000) Cache[texture] = hit;
            }
            return ReferenceEquals(hit, NoHit) ? null : hit;
        }

        static Color Scale(Color c, float k)
        {
            return new Color((byte)Math.Min(255f, c.R * k), (byte)Math.Min(255f, c.G * k), (byte)Math.Min(255f, c.B * k), (byte)Math.Min(255f, c.A * k));
        }

        // ---------------- animation state (keyed by control / rect hash), pruned every few seconds
        static readonly Dictionary<object, float[]> State = new Dictionary<object, float[]>();
        static readonly Dictionary<long, float[]> RState = new Dictionary<long, float[]>();
        static readonly List<object> pruneO = new List<object>();
        static readonly List<long> pruneL = new List<long>();
        static float lastPrune;
        // s[0] last seen, s[1] animated value, s[2] aux, s[3] appear time, s[4] init flag, s[5..9] rect
        static float[] St(object key)
        {
            float[] st;
            if (!State.TryGetValue(key, out st)) { st = new float[10]; st[0] = -100f; st[3] = -100f; State[key] = st; }
            return st;
        }
        static float[] StL(long key)
        {
            float[] st;
            if (!RState.TryGetValue(key, out st)) { st = new float[10]; st[0] = -100f; st[3] = -100f; RState[key] = st; }
            return st;
        }
        // GPS / entity marker animation state. Markers are drawn from the HUD worker thread (async HUD draw),
        // so they use their own dictionary guarded by a lock and never touch State / RState.
        static readonly Dictionary<long, float[]> MState = new Dictionary<long, float[]>();
        static readonly List<long> pruneM = new List<long>();
        static readonly object MLock = new object();
        static float lastMPrune;
        static float[] StM(long key)
        {
            float[] st;
            lock (MLock)
            {
                float t = Seconds;
                if (t - lastMPrune >= 5f || t < lastMPrune)
                {
                    lastMPrune = t;
                    pruneM.Clear();
                    foreach (var kv in MState) if (t - kv.Value[0] > 5f || t < kv.Value[0]) pruneM.Add(kv.Key);
                    foreach (var k in pruneM) MState.Remove(k);
                }
                if (!MState.TryGetValue(key, out st)) { st = new float[10]; st[0] = -100f; st[3] = -100f; MState[key] = st; }
            }
            return st;
        }
        static void Prune()
        {
            float t = Seconds;
            if (t - lastPrune < 5f && t >= lastPrune) return;
            lastPrune = t;
            pruneO.Clear(); pruneL.Clear();
            foreach (var kv in State) if (t - kv.Value[0] > 5f || t < kv.Value[0]) pruneO.Add(kv.Key);
            foreach (var kv in RState) if (t - kv.Value[0] > 5f || t < kv.Value[0]) pruneL.Add(kv.Key);
            foreach (var k in pruneO) State.Remove(k);
            foreach (var k in pruneL) RState.Remove(k);
        }
        // touch: returns dt since last seen (clamped) and marks "appear" when unseen for > gap seconds
        static float Touch(float[] st, float gap)
        {
            float t = Seconds;
            float dt = t - st[0];
            if (dt > gap || dt < 0f) { st[3] = t; dt = 0f; }
            st[0] = t;
            return Math.Min(dt, 0.1f);
        }
        static float Approach(float v, float target, float speed) => v + (target - v) * Math.Min(1f, speed);
        static float Hash(float x) { float h = (float)Math.Sin(x * 12.9898f) * 43758.547f; return h - (float)Math.Floor(h); }

        static void SpritePrefix(ref string texture, ref RectangleF destination, ref Color color, ref float rotation, string targetTexture)
        {
            try { SpritePrefixImpl(ref texture, ref destination, ref color, ref rotation, targetTexture); }
            catch { }
        }

        static void SpritePrefixImpl(ref string texture, ref RectangleF destination, ref Color color, ref float rotation, string targetTexture)
        {
            if (texture == null || targetTexture != null) return;
            string hit = Lookup(texture);
            if (hit == null) return;
            texture = hit;
            if (Markers.Contains(hit))
            {
                if (!animOn) return;
                // GPS / entity markers: rotate + scale in when they appear, GPS pulses softly
                long key = ((long)hit.GetHashCode() << 32) ^ (uint)color.PackedValue;
                var st = StM(key); Touch(st, 1.0f);
                float p = (Seconds - st[3]) / 0.4f;
                if (p < 1f)
                {
                    float e = 1f - (1f - p) * (1f - p);
                    rotation += (1f - e) * 1.5708f;
                    float k = 1.7f - 0.7f * e;
                    float cx = destination.X + destination.Width / 2f, cy = destination.Y + destination.Height / 2f;
                    destination = new RectangleF(cx - destination.Width * k / 2f, cy - destination.Height * k / 2f, destination.Width * k, destination.Height * k);
                    color = Scale(color, 0.4f + 0.6f * e);
                }
                else if (ReferenceEquals(hit, markerGps)) color = Scale(color, 0.85f + 0.15f * (float)Math.Sin(Seconds * 3f));
                return;
            }
            if (Pulse.Contains(hit)) color = Scale(color, 0.88f + 0.12f * (float)Math.Sin(Seconds * 4.2f));
            else if (Breathe.Contains(hit)) color = Scale(color, 0.93f + 0.07f * (float)Math.Sin(Seconds * 1.8f));
        }

        static void SpriteExtPrefix(ref string texture, string targetTexture)
        {
            if (texture == null || targetTexture != null) return;
            string hit = Lookup(texture);
            if (hit != null) texture = hit;
        }

        static void Sprite(string tex, float x, float y, float w, float h, Color c, bool ignoreBounds = false)
        {
            if (tex == null || w <= 0f || h <= 0f || c.A == 0) return;
            var r = new RectangleF(x, y, w, h);
            MyRenderProxy.DrawSprite(tex, ref r, null, c, 0f, ignoreBounds, true);
        }
        static void SpriteSrc(string tex, float x, float y, float w, float h, Rectangle src, Color c, bool ignoreBounds = false)
        {
            if (tex == null || w <= 0f || h <= 0f || c.A == 0) return;
            var r = new RectangleF(x, y, w, h);
            MyRenderProxy.DrawSprite(tex, ref r, src, c, 0f, ignoreBounds, true);
        }

        static float Unit => Math.Max(0.5f, MyGuiManager.GetScreenSizeFromNormalizedSize(new Vector2(0f, 1f)).Y / 1080f);

        static void Outline(float x, float y, float w, float h, float t, Color c, bool ib = false)
        {
            Sprite(ovPx, x, y, w, t, c, ib);
            Sprite(ovPx, x, y + h - t, w, t, c, ib);
            Sprite(ovPx, x, y + t, t, h - 2 * t, c, ib);
            Sprite(ovPx, x + w - t, y + t, t, h - 2 * t, c, ib);
        }

        // outline that draws itself in from the corners (p = 0..1)
        static void OutlineP(float x, float y, float w, float h, float t, Color c, float p, bool ib = false)
        {
            if (p >= 1f) { Outline(x, y, w, h, t, c, ib); return; }
            if (p <= 0f) return;
            Sprite(ovPx, x, y, w * p, t, c, ib);
            Sprite(ovPx, x + w - w * p, y + h - t, w * p, t, c, ib);
            Sprite(ovPx, x + w - t, y, t, h * p, c, ib);
            Sprite(ovPx, x, y + h - h * p, t, h * p, c, ib);
        }

        // corner brackets + dots at fixed pixel size around a pixel rectangle
        static void Frame(float x, float y, float w, float h, float alpha, bool dots, bool ib = false, float size = 30f)
        {
            float u = Unit, s = size * u;
            if (w < s * 2.2f || h < s * 1.2f) s = Math.Min(w, h) * 0.4f;
            var c = A(alpha);
            float o = 3f * u;
            Sprite(ovTL, x - o, y - o, s, s, c, ib);
            Sprite(ovBR, x + w - s + o, y + h - s + o, s, s, c, ib);
            if (dots && ovDots != null && w > 200f * u)
            {
                float dw = 42f * u, dh = dw / 4f;
                Sprite(ovDots, x + 14f * u, y + h - dh - 6f * u, dw, dh, A(alpha * 0.9f), ib);
                Sprite(ovDots, x + w - dw - 10f * u, y + 6f * u, dw, dh, A(alpha * 0.9f), ib);
            }
        }

        // full "window" look shared by menus and the block info: double outline, corners, status marks, appear animation
        static void Window(float x, float y, float w, float h, float alpha, float appear, bool ib)
        {
            float u = Unit;
            float p = animOn ? Math.Min(1f, appear / 0.35f) : 1f;
            float pe = 1f - (1f - p) * (1f - p);
            OutlineP(x, y, w, h, Math.Max(1f, 1.2f * u), Tint(PET, 0.75f * alpha), pe, ib);
            float ins = 7f * u;
            OutlineP(x + ins, y + ins, w - 2 * ins, h - 2 * ins, Math.Max(1f, u), Tint(PET, 0.22f * alpha), pe, ib);
            float slide = (1f - pe) * 18f * u;
            Frame(x - slide, y - slide, w + 2 * slide, h + 2 * slide, alpha * pe, true, ib, 34f);
            if (ovStatus != null && w > 300f * u)
            {
                float sw = 48f * u, sh = 12f * u, t = Seconds;
                float blink = animOn && ((int)(t * 2.5f) % 7 == 0) ? 0.35f : 1f;
                float br = (0.75f + 0.25f * (float)Math.Sin(t * 1.6f)) * blink;
                Sprite(ovStatus, x + 40f * u, y + 4f * u, sw * pe, sh, A(alpha * br * pe), ib);
                Sprite(ovStatus, x + w - 40f * u - sw, y + h - 4f * u - sh, sw * pe, sh, A(alpha * 0.7f * pe), ib);
            }
            if (animOn && appear < 0.5f && ovScan != null)
            {
                float q = appear / 0.5f;
                Sprite(ovScan, x, y + h * q - 8f * u, w, 16f * u, A(alpha * (1f - q) * 0.9f), ib);
            }
        }

        static void InnerShadow(float x, float y, float w, float h, float alpha, float depth)
        {
            var c = A(alpha);
            Sprite(ovShT, x, y, w, depth, c); Sprite(ovShB, x, y + h - depth, w, depth, c);
            Sprite(ovShL, x, y, depth, h, c); Sprite(ovShR, x + w - depth, y, depth, h, c);
        }

        // tiled hologram pattern (fixed pixel size, never stretched)
        static void Holo(float x, float y, float w, float h, float alpha, bool ib)
        {
            if (ovHolo == null || alpha < 0.01f) return;
            float tile = 256f * Unit;
            var c = A(alpha);
            for (float ty = y; ty < y + h - 0.5f; ty += tile)
                for (float tx = x; tx < x + w - 0.5f; tx += tile)
                {
                    float tw = Math.Min(tile, x + w - tx), th = Math.Min(tile, y + h - ty);
                    SpriteSrc(ovHolo, tx, ty, tw, th, new Rectangle(0, 0, Math.Max(1, (int)(256f * tw / tile)), Math.Max(1, (int)(256f * th / tile))), c, ib);
                }
        }

        // ---------------- window backgrounds: window look, holo layer at low opacity (with rare flicker), light sweep
        static void SpritePostfix(string texture, ref RectangleF destination, Color color, string targetTexture, bool ignoreBounds)
        {
            if (targetTexture != null || texture == null || !Screens.Contains(texture)) return;
            if (destination.Height < 64f || color.A < 4) return;
            float bgA = color.A / 255f;
            float alpha = FrameAlpha(bgA);
            float u = Unit;
            float x = destination.X, y = destination.Y, w = destination.Width, h = destination.Height;
            Prune();
            long key = ((long)(int)(x / 4f) * 73856093L) ^ ((long)(int)(y / 4f) * 19349663L) ^ ((long)(int)(w / 4f) * 83492791L);
            var st = StL(key); Touch(st, 0.25f);
            float appear = Seconds - st[3];
            float low = 1f - Bk;
            if (low > 0.15f)
            {
                float flick = animOn && Hash((float)Math.Floor(Seconds * 10f)) > 0.94f ? 1.7f : 1f;
                Holo(x + 2f * u, y + 2f * u, w - 4f * u, h - 4f * u, 0.55f * low * alpha * flick, ignoreBounds);
            }
            Window(x, y, w, h, alpha, appear, ignoreBounds);
            if (!sweepOn || ovSweep == null) return;
            const float period = 9f, travel = 3.2f;
            float t = Seconds % period;
            if (t > travel) return;
            float f = t / travel;
            float bandH = Math.Max(24f, h * 0.10f);
            float yy = y - bandH + (h + bandH) * f;
            float y0 = Math.Max(yy, y), y1 = Math.Min(yy + bandH, y + h);
            if (y1 - y0 < 2f) return;
            float a = 0.07f * alpha * (float)Math.Sin(f * Math.PI);
            Sprite(ovSweep, x + w * 0.015f, y0, w * 0.97f, y1 - y0, A(a), ignoreBounds);
        }

        // ---------------- grids: reading plate at low opacity + filled-slot glow
        static bool MenuGrid(MyGuiControlGrid g)
        {
            var st = fStyle(g);
            return st != null && st.ItemTexture.Normal != null && Lookup(st.ItemTexture.Normal) != null;
        }

        static void GridPrefix(MyGuiControlGrid __instance, float transitionAlpha)
        {
            try
            {
                float low = 1f - Bk;
                if (ovPlate == null || low < 0.15f || !MenuGrid(__instance)) return;
                var r = Px(__instance);
                float p = 6f * Unit;
                Sprite(ovPlate, r.X - p, r.Y - p, r.Width + 2 * p, r.Height + 2 * p, A(transitionAlpha * low * 0.3f));
            }
            catch { }
        }

        static void GridPostfix(MyGuiControlGrid __instance, float transitionAlpha)
        {
            if (ovSlot == null) return;
            try
            {
                if (!MenuGrid(__instance)) return;
                var vis = fVisible(__instance);
                var items = __instance.Items;
                int cols = Math.Max(1, __instance.ColumnsCount);
                var size = __instance.ItemSize;
                var col = A(transitionAlpha * (__instance.Enabled ? 1f : 0.5f));
                int end = Math.Min(vis.Y, items.Count);
                for (int i = Math.Max(0, vis.X); i < end; i++)
                {
                    if (items[i] == null) continue;
                    MyGuiManager.DrawSpriteBatch(ovSlot, __instance.GetDrawPositionTopLeft(i % cols, i / cols), size, col, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
                }
                int mo = __instance.MouseOverIndex;
                if (animOn && ovScan != null && mo >= Math.Max(0, vis.X) && mo < end)
                {
                    var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(__instance.GetDrawPositionTopLeft(mo % cols, mo / cols));
                    var sz = MyGuiManager.GetScreenSizeFromNormalizedSize(size);
                    float q = (Seconds * 1.3f) % 1f, u = Unit;
                    Sprite(ovScan, tl.X + 2f * u, tl.Y + sz.Y * q - 3f * u, sz.X - 4f * u, 6f * u, A(transitionAlpha * 0.7f * (float)Math.Sin(q * Math.PI)));
                }
            }
            catch { }
        }

        static RectangleF Px(MyGuiControlBase c)
        {
            var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(c.GetPositionAbsoluteTopLeft());
            var sz = MyGuiManager.GetScreenSizeFromNormalizedSize(c.Size);
            return new RectangleF(tl.X, tl.Y, sz.X, sz.Y);
        }

        // ---------------- flat vanilla rectangles (production buttons, blueprint icons, dropdowns ...) get glass frames
        // 0 = not ours, 1 = normal, 2 = hover, 3 = selected / active / focus
        static int KindOf(MyGuiCompositeTexture t)
        {
            if (t == null) return 0;
            int k;
            lock (CompKind)
            {
                if (CompKind.TryGetValue(t, out k)) return k;
                string p = (t.Center.Texture ?? t.LeftTop.Texture ?? t.CenterTop.Texture ?? "").ToLowerInvariant();
                k = 0;
                if (p.Contains("rectangle_dark") || p.Contains("rectangle_button") || p.Contains("darkbluebackground") || p.Contains("combobox_default") || p.Contains("rectangle_neutral"))
                    k = p.Contains("highlight") ? 2 : (p.Contains("active") || p.Contains("checked") || p.Contains("focus")) ? 3 : 1;
                else if (p.Contains("button_default") || p.Contains("button_skins_default")) k = 4;
                CompKind[t] = k;
            }
            return k;
        }

        static void GlassFrame(RectangleF r, int kind, float alpha, float hover)
        {
            float u = Unit;
            if (r.Width < 14f * u || r.Height < 14f * u) return;
            float t = Math.Max(1f, 1.1f * u);
            if (kind != 4)
            {
                Color line = kind == 1 ? Tint(PET, 0.65f * alpha) : Tint(ICE, (kind == 2 ? 0.9f : 0.8f) * alpha);
                Outline(r.X, r.Y, r.Width, r.Height, t, line);
            }
            // hover: soft glow fades in, corner ticks slide outwards
            float slide = hover * 3f * u;
            float s = Math.Min(16f * u, Math.Min(r.Width, r.Height) * 0.45f);
            Color tick = (kind == 1 || kind == 4) && hover < 0.05f ? Tint(PETHI, 0.9f * alpha) : Tint(ICEHI, alpha);
            float tt = Math.Max(1.5f, 2f * u);
            if (kind != 4 || hover > 0.02f)
            {
                Color tk = kind == 4 ? Tint(ICEHI, alpha * hover) : tick;
                float x0 = r.X - slide, y0 = r.Y - slide, x1 = r.X + r.Width + slide, y1 = r.Y + r.Height + slide;
                Sprite(ovPx, x0, y0, s, tt, tk); Sprite(ovPx, x0, y0, tt, s, tk);
                Sprite(ovPx, x1 - s, y1 - tt, s, tt, tk); Sprite(ovPx, x1 - tt, y1 - s, tt, s, tk);
            }
            if (kind == 3)
            {
                float bw = r.Width * 0.6f;
                Sprite(ovPx, r.X + (r.Width - bw) / 2f, r.Y + r.Height - 3f * u, bw, Math.Max(1.5f, 2f * u), Tint(ICE, alpha));
                if (ovTab != null) Sprite(ovTab, r.X, r.Y, r.Width, r.Height, A(0.55f * alpha));
            }
            if (hover > 0.01f && ovTab != null) Sprite(ovTab, r.X, r.Y, r.Width, r.Height, A(0.4f * alpha * hover));
        }

        static MyGuiControlBase rippleCtl;
        static float rippleT = -10f;

        static void BackgroundPostfix(MyGuiControlBase __instance, float transitionAlpha)
        {
            try
            {
                if (__instance is MyGuiControlInventoryOwner)
                {
                    var r0 = Px(__instance);
                    float u = Unit, a0 = Math.Min(1f, transitionAlpha / Math.Max(0.05f, Bk));
                    float hh = Math.Min(r0.Height, 74f * u);
                    Sprite(ovBand, r0.X, r0.Y, r0.Width, hh, A(transitionAlpha));
                    Sprite(ovLine, r0.X + 4f * u, r0.Y - 4f * u, r0.Width - 8f * u, 8f * u, A(a0 * 0.95f));
                    Outline(r0.X, r0.Y, r0.Width, r0.Height, Math.Max(1f, u), Tint(PET, 0.35f * a0));
                    Frame(r0.X, r0.Y, r0.Width, r0.Height, a0 * 0.85f, false);
                    return;
                }
                int kind = KindOf(__instance.BackgroundTexture);
                if (kind == 0 || __instance.ColorMask.W <= 0f) return;
                var r = Px(__instance);
                float a = Math.Min(1f, transitionAlpha / Math.Max(0.05f, Bk)) * (__instance.Enabled ? 1f : 0.45f);
                float hover = 0f;
                bool hot = __instance.Enabled && (__instance.HasHighlight || __instance.IsMouseOver);
                if (animOn)
                {
                    var st = St(__instance);
                    float dt = Touch(st, 0.5f);
                    st[1] = Approach(st[1], hot ? 1f : 0f, dt * 9f);
                    hover = st[1];
                    if (hot && MyInput.Static != null && MyInput.Static.IsNewPrimaryButtonPressed()) { rippleCtl = __instance; rippleT = Seconds; }
                }
                else if (hot) hover = 1f;
                GlassFrame(r, kind, a, hover);
                if (animOn && ReferenceEquals(rippleCtl, __instance) && ovRing != null)
                {
                    float q = (Seconds - rippleT) / 0.45f;
                    if (q >= 0f && q < 1f)
                    {
                        float sz = Math.Max(r.Width, r.Height) * (0.25f + 0.95f * q);
                        Sprite(ovRing, r.X + r.Width / 2f - sz / 2f, r.Y + r.Height / 2f - sz / 2f, sz, sz, A(a * (1f - q) * 0.85f));
                    }
                }
            }
            catch { }
        }

        static void TextboxPostfix(MyGuiControlTextbox __instance, float transitionAlpha)
        {
            try
            {
                if (!__instance.Visible) return;
                int kind = __instance.HasFocus ? 3 : __instance.IsMouseOver ? 2 : 1;
                var r = Px(__instance);
                float a = Math.Min(1f, transitionAlpha / Math.Max(0.05f, Bk)) * (__instance.Enabled ? 1f : 0.45f);
                float u = Unit, t = Math.Max(1f, 1.1f * u);
                Color line = kind == 1 ? Tint(PET, 0.6f * a) : Tint(ICE, 0.85f * a);
                Outline(r.X, r.Y, r.Width, r.Height, t, line);
                float s = Math.Min(14f * u, r.Height * 0.45f), tt = Math.Max(1.5f, 2f * u);
                Color tick = kind == 1 ? Tint(PETHI, 0.85f * a) : Tint(ICEHI, a);
                Sprite(ovPx, r.X, r.Y, s, tt, tick); Sprite(ovPx, r.X, r.Y, tt, s, tick);
                Sprite(ovPx, r.X + r.Width - s, r.Y + r.Height - tt, s, tt, tick); Sprite(ovPx, r.X + r.Width - tt, r.Y + r.Height - s, tt, s, tick);
                if (kind == 3) Sprite(ovPx, r.X + 4f * u, r.Y + r.Height - 2f * u, r.Width - 8f * u, Math.Max(1f, 1.5f * u), Tint(ICE, 0.9f * a));
            }
            catch { }
        }

        // ---------------- scrollable lists: reading plate + inner shadow (below), outline + corners (above)
        static void ListPrefix(MyGuiControlList __instance, float transitionAlpha)
        {
            try
            {
                var r = Px(__instance);
                float u = Unit;
                if (r.Width < 60f * u || r.Height < 60f * u) return;
                float low = 1f - Bk;
                if (ovPlate != null && low > 0.15f) Sprite(ovPlate, r.X, r.Y, r.Width, r.Height, A(transitionAlpha * low * 0.28f));
                InnerShadow(r.X, r.Y, r.Width, r.Height, transitionAlpha * 0.3f, 14f * u);
            }
            catch { }
        }

        static void ListPostfix(MyGuiControlList __instance, float transitionAlpha)
        {
            try
            {
                var r = Px(__instance);
                float u = Unit;
                if (r.Width < 60f * u || r.Height < 60f * u) return;
                float a = Math.Min(1f, transitionAlpha / Math.Max(0.05f, Bk));
                Outline(r.X, r.Y, r.Width, r.Height, Math.Max(1f, 1.1f * u), Tint(PET, 0.6f * a));
                Frame(r.X, r.Y, r.Width, r.Height, a * 0.9f, false, false, 26f);
            }
            catch { }
        }

        // ---------------- tabs: selected tab glows, underline slides to the new tab, others slightly dimmed
        static void TabsPostfix(MyGuiControlTabControl __instance, float transitionAlpha)
        {
            try
            {
                var pages = fPages(__instance);
                if (pages == null || pages.Count == 0) return;
                Vector2 pos = __instance.GetPositionAbsoluteTopLeft() + __instance.ButtonsOffset;
                Vector2 size = __instance.TabButtonSize;
                var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(pos);
                var sz = MyGuiManager.GetScreenSizeFromNormalizedSize(size);
                var mouse = MyGuiManager.MouseCursorPosition;
                float u = Unit, a = Math.Min(1f, transitionAlpha / Math.Max(0.05f, Bk));
                int n = 0;
                float x = tl.X, selX = -1f;
                foreach (var kv in pages)
                {
                    if (!kv.Value.IsTabVisible) continue;
                    bool sel = __instance.SelectedPage == kv.Key;
                    Vector2 p0 = pos + new Vector2(size.X * n, 0f);
                    bool hover = mouse.X >= p0.X && mouse.X <= p0.X + size.X && mouse.Y >= p0.Y && mouse.Y <= p0.Y + size.Y;
                    if (sel)
                    {
                        selX = x;
                        Sprite(ovTab, x + 2f * u, tl.Y + 2f * u, sz.X - 4f * u, sz.Y - 4f * u, A(a * (0.85f + 0.15f * (float)Math.Sin(Seconds * 1.8f))));
                        Sprite(ovPx, x + sz.X * 0.5f - 3f * u, tl.Y + 4f * u, 6f * u, 2f * u, Tint(ICE, a));
                    }
                    else if (!hover && ovPlate != null)
                        Sprite(ovPlate, x + 3f * u, tl.Y + 3f * u, sz.X - 6f * u, sz.Y - 6f * u, A(0.18f * transitionAlpha));
                    x += sz.X; n++;
                }
                if (selX >= 0f)
                {
                    float ux = selX;
                    if (animOn)
                    {
                        var st = St(__instance);
                        float dt = Touch(st, 0.5f);
                        if (st[4] == 0f || Seconds - st[3] < 0.01f) { st[1] = selX; st[4] = 1f; }
                        st[1] = Approach(st[1], selX, dt * 12f);
                        ux = st[1];
                    }
                    Sprite(ovPx, ux + sz.X * 0.18f, tl.Y + sz.Y - 3f * u, sz.X * 0.64f, Math.Max(1.5f, 2.5f * u), Tint(ICEHI, a));
                }
                if (n > 0 && ovLine != null)
                    Sprite(ovLine, tl.X, tl.Y + sz.Y + 1f * u, sz.X * n, 8f * u, A(a * 0.9f));
            }
            catch { }
        }

        // ---------------- vertical scrollbar: thin glowing rail, diamond end caps, thumb glow + trail
        static void ScrollPrefix(MyVScrollbar __instance, Color colorMask)
        {
            try
            {
                if (ovVGlow == null || !__instance.Visible || !canScroll(__instance)) return;
                var owner = fOwner(__instance);
                if (owner == null) return;
                Vector2 tln = owner.GetPositionAbsoluteCenter() + fBarPos(__instance);
                var p = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(tln);
                var s = MyGuiManager.GetScreenSizeFromNormalizedSize(__instance.Size);
                if (s.Y < 20f) return;
                float a = colorMask.A / 255f;
                float u = Unit;
                float cx = p.X + s.X / 2f;
                Sprite(ovVGlow, cx - 4f * u, p.Y + 6f * u, 8f * u, s.Y - 12f * u, A(a * 0.6f));
                float d = 10f * u;
                Sprite(ovDiamond, cx - d / 2f, p.Y - d / 2f + 2f * u, d, d, A(a * 0.9f));
                Sprite(ovDiamond, cx - d / 2f, p.Y + s.Y - d / 2f - 2f * u, d, d, A(a * 0.9f));
                // thumb position (same formula as vanilla)
                float max = fMax(__instance), page = fPage(__instance);
                var caret = fCaret(__instance);
                if (max - page <= 0f) return;
                float cy = __instance.Value * (__instance.Size.Y - caret.Y) / (max - page);
                var c0 = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(tln + new Vector2(0f, cy));
                var cs = MyGuiManager.GetScreenSizeFromNormalizedSize(caret);
                float mid = c0.Y + cs.Y / 2f;
                if (__instance.HasHighlight) Sprite(ovVGlow, cx - 10f * u, c0.Y - 4f * u, 20f * u, cs.Y + 8f * u, A(a * 0.5f));
                if (!animOn) return;
                var st = St(__instance);
                float dt = Touch(st, 0.5f);
                if (st[4] == 0f) { st[1] = mid; st[4] = 1f; }
                st[1] = Approach(st[1], mid, dt * 7f);
                float gap = mid - st[1];
                if (Math.Abs(gap) > 3f * u)
                {
                    float y0 = Math.Min(mid, st[1]), y1 = Math.Max(mid, st[1]);
                    Sprite(ovVGlow, cx - 6f * u, y0, 12f * u, y1 - y0, A(a * Math.Min(0.7f, Math.Abs(gap) / (40f * u))));
                }
            }
            catch { }
        }

        // ---------------- buttons: text always white, ice cyan on hover (vanilla used dark text on bright boxes)
        static void ButtonTextPostfix(MyGuiControlButton __instance)
        {
            try
            {
                ref Vector4 c = ref fTextColor(__instance);
                if (__instance.HasHighlight && __instance.Enabled) { c = TextHover; return; }
                float lum = c.X * 0.3f + c.Y * 0.55f + c.Z * 0.15f;
                if (lum < 0.45f) c = TextWhite;
            }
            catch { }
        }

        // ---------------- block info (build mode) in the helmet-HUD palette
        static void BlockStylePostfix(ref MyGuiControlBlockInfo.MyControlBlockInfoStyle __result)
        {
            __result.BackgroundColormask = new Vector4(0.02f, 0.07f, 0.09f, 0.25f);
            __result.TitleBackgroundColor = new Vector4(0.07f, 0.23f, 0.28f, 0.0f);
            __result.LeftColumnBackgroundColor = new Vector4(0.05f, 0.15f, 0.2f, 0.18f);
            __result.IntegrityBackgroundColor = new Vector4(0.04f, 0.12f, 0.16f, 0.55f);
            __result.IntegrityForegroundColor = new Vector4(0.65f, 0.9f, 0.98f, 0.95f);
            __result.IntegrityForegroundColorOverCritical = new Vector4(0.3f, 0.75f, 0.85f, 0.9f);
            __result.TitleSeparatorColor = new Vector4(0.65f, 0.9f, 0.98f, 1f);
            __result.ComponentLineDefaultColor = new Vector4(0.72f, 0.85f, 0.88f, 1f);
        }

        static RectangleF InfoRect(MyGuiControlBase c)
        {
            var r = Px(c);
            float x0 = r.X, y0 = r.Y, x1 = r.X + r.Width, y1 = r.Y + r.Height;
            foreach (var e in c.Elements)
            {
                if (e == null || !e.Visible) continue;
                var cr = Px(e);
                if (cr.Width <= 0f || cr.Height <= 0f) continue;
                x0 = Math.Min(x0, cr.X); y0 = Math.Min(y0, cr.Y); x1 = Math.Max(x1, cr.X + cr.Width); y1 = Math.Max(y1, cr.Y + cr.Height);
            }
            var parent = c as MyGuiControlParent;
            if (parent != null)
                foreach (var e in parent.Controls)
                {
                    if (e == null || !e.Visible) continue;
                    var cr = Px(e);
                    if (cr.Width <= 0f || cr.Height <= 0f) continue;
                    x0 = Math.Min(x0, cr.X); y0 = Math.Min(y0, cr.Y); x1 = Math.Max(x1, cr.X + cr.Width); y1 = Math.Max(y1, cr.Y + cr.Height);
                }
            return new RectangleF(x0, y0, x1 - x0, y1 - y0);
        }

        // block info / context help: glass window drawn underneath (rect of last frame)
        static void InfoPrefix(MyGuiControlBase __instance, float transitionAlpha)
        {
            try
            {
                if (!__instance.Visible) return;
                var st = St(__instance);
                Touch(st, 0.3f);
                if (st[4] == 0f) return;
                float x = st[5], y = st[6], w = st[7], h = st[8];
                if (w < 20f || h < 20f) return;
                float u = Unit, a = transitionAlpha;
                float p = animOn ? Math.Min(1f, (Seconds - st[3]) / 0.3f) : 1f;
                if (glassTex != null) Sprite(glassTex, x, y, w, h, A(a * 0.9f * p));
                Holo(x + 2f * u, y + 2f * u, w - 4f * u, h - 4f * u, 0.25f * a * p, false);
                Sprite(ovBand, x, y, w, Math.Min(h, 62f * u), A(a * p));
            }
            catch { }
        }

        static void InfoFramePostfix(MyGuiControlBase __instance, float transitionAlpha)
        {
            try
            {
                if (!__instance.Visible) return;
                var r = InfoRect(__instance);
                if (r.Width < 20f || r.Height < 20f) return;
                float u = Unit, a = transitionAlpha;
                float pad = 6f * u;
                r = new RectangleF(r.X - pad, r.Y - pad, r.Width + 2 * pad, r.Height + 2 * pad);
                var st = St(__instance);
                st[5] = r.X; st[6] = r.Y; st[7] = r.Width; st[8] = r.Height; st[4] = 1f;
                float appear = Seconds - st[3];
                var bi = __instance as MyGuiControlBlockInfo;
                if (bi != null)
                {
                    // integrity column: segmented bar in a glass frame
                    var ib = fIntegrityBg != null ? fIntegrityBg(bi) : null;
                    if (ib != null && ib.Visible)
                    {
                        var ir = Px(ib);
                        if (ir.Height > 20f * u)
                        {
                            Color gap = new Color(0.01f * a, 0.03f * a, 0.04f * a, 0.85f * a);
                            for (float yy = ir.Y + 7f * u; yy < ir.Y + ir.Height - 2f * u; yy += 7f * u)
                                Sprite(ovPx, ir.X, yy, ir.Width, Math.Max(1f, 1.5f * u), gap);
                            Outline(ir.X, ir.Y, ir.Width, ir.Height, Math.Max(1f, u), Tint(PET, 0.7f * a));
                            Frame(ir.X, ir.Y, ir.Width, ir.Height, a * 0.8f, false, false, 14f);
                        }
                    }
                    // component rows: faint stripes + slot frames around icons
                    int row = 0;
                    foreach (var e in bi.Elements)
                    {
                        if (e == null || !e.Visible || e.GetType().Name != "ComponentLineControl") continue;
                        var er = Px(e);
                        if ((row++ & 1) == 0) Sprite(ovPx, er.X, er.Y, er.Width, er.Height, Tint(PET, 0.07f * a));
                        foreach (var sub in e.Elements)
                        {
                            if (!(sub is MyGuiControlImage) || !sub.Visible) continue;
                            var sr = Px(sub);
                            if (sr.Width < 6f) continue;
                            float g = 2f * u;
                            Sprite(ovSlot, sr.X - g, sr.Y - g, sr.Width + 2 * g, sr.Height + 2 * g, A(a * 0.9f));
                            break;
                        }
                    }
                }
                Sprite(ovLine, r.X + 4f * u, r.Y - 4f * u, r.Width - 8f * u, 8f * u, A(a * 0.95f));
                Window(r.X, r.Y, r.Width, r.Height, a, appear, false);
            }
            catch { }
        }

        // ---------------- chat: relation colours in the HUD palette
        static void ChatItemPrefix(MyChatItem item)
        {
            try
            {
                if (item == null) return;
                chatNewT = Seconds;
                item.SenderColor = MapSender(item.SenderColor, item.Sender);
                if (item.MessageColor == Color.White) item.MessageColor = new Color(214, 230, 235);
                else if (item.MessageColor == Color.LimeGreen) item.MessageColor = new Color(130, 236, 172);
                else if (item.MessageColor == Color.Violet) item.MessageColor = new Color(200, 166, 255);
            }
            catch { }
        }

        static float chatNewT = -10f;
        static readonly Color[] NamePalette = { new Color(110, 214, 228), new Color(255, 190, 110), new Color(150, 232, 170), new Color(196, 170, 255), new Color(255, 150, 150), new Color(240, 225, 140) };
        static Color MapSender(Color c, string sender)
        {
            if (c == Color.CornflowerBlue) return new Color(200, 245, 255);   // you: ice
            if (c == Color.LightGreen) return new Color(120, 236, 166);       // faction / allies
            if (c == Color.PaleGoldenrod) return new Color(80, 186, 204);     // neutral: petrol
            if (c == Color.Crimson) return new Color(255, 96, 86);            // enemies
            if (c == Color.Purple) return new Color(196, 150, 255);           // admin
            if ((c == Color.White || c == Color.Blue) && !string.IsNullOrEmpty(sender))
            {
                int h = 0; foreach (char ch in sender) h = h * 31 + ch;
                return NamePalette[(h & 0x7fffffff) % NamePalette.Length];
            }
            return c;
        }

        // chat: holographic comms panel behind the visible lines
        static void ChatDrawPrefix(MyHudControlChat __instance, float transitionAlpha)
        {
            try
            {
                if (ovChat == null || MyHud.Chat == null || MyHud.Chat.Messages.Count == 0) return;
                float a = transitionAlpha * fFade(__instance);
                if (a < 0.02f) return;
                var r = Px(__instance);
                float u = Unit;
                var ts = MyGuiManager.GetScreenSizeFromNormalizedSize(__instance.TextSize);
                float pad = 10f * u;
                float h = Math.Min(r.Height, ts.Y + pad * 2f);
                if (h < 12f * u) return;
                float x = r.X - pad, y = r.Y + r.Height - h, w = r.Width + pad * 2f;
                Sprite(ovChat, x, y, w, h, A(a));
                Sprite(ovLine, x + 4f * u, y - 4f * u, w * 0.6f, 8f * u, A(a * 0.9f));
                Frame(x, y, w, h, a * 0.85f, false);
                var lbl = MyGuiManager.GetNormalizedCoordinateFromScreenCoordinate(new Vector2(x + 6f * u, y - 22f * u));
                MyGuiManager.DrawString("White", "COMMS", lbl, 0.55f, Tint(ICE, a));
                float q = (Seconds - chatNewT) / 0.7f;
                if (animOn && q >= 0f && q < 1f)
                {
                    float lh = 26f * u;
                    Sprite(ovTab, x, y + h - lh - pad * 0.5f, w * Math.Min(1f, q * 2.5f), lh, A(a * (1f - q) * 0.9f));
                    Sprite(ovScan, x, y + h - pad * 0.5f - 3f * u, w * Math.Min(1f, q * 2.5f), 6f * u, A(a * (1f - q)));
                }
            }
            catch { }
        }

        static string Resolve(string tex)
        {
            string r;
            if (Map.TryGetValue(tex, out r)) return r;
            string t = tex.Replace('/', '\\');
            int i = t.IndexOf("Textures\\GUI\\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) i = t.IndexOf("Textures\\HUD\\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            if (i > 0 && t.IndexOf("\\Content\\", StringComparison.OrdinalIgnoreCase) < 0) return null;
            return Map.TryGetValue(t.Substring(i), out r) ? r : null;
        }

        public void Dispose() { harmony?.UnpatchAll(harmony.Id); }
    }
}
