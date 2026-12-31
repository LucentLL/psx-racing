using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE DESKTOP'S OWN PICTURES (desktop-1224): the new icons, the 16 x 16 versions for title bars and the task bar, the
    /// window buttons' glyphs and the wallpaper tiles. The two full-screen Windoors pictures use the PC's own Resources folder.
    /// A big icon is a list of steps on a 48 x 48 sheet - B box, D disc, L line, each with its colour - and gets the same
    /// black outline and top left light as the others (LifeHomeScreen.PixArt); a small one is its sixteen rows.
    /// </summary>
    public static class PcDeskArt
    {
        static readonly Dictionary<string, string> Big = new Dictionary<string, string>
        {
            { "mine", "B,7,4,40,29,d8d0b8;B,11,8,36,25,06504e;B,12,9,35,24,0a7c78;B,14,11,20,12,8fe0da;B,14,11,15,15,8fe0da;B,25,13,32,23,ffd65c;B,25,13,28,24,208a82;B,33,27,36,27,58c050;B,18,30,29,32,a8a088;B,4,33,43,44,d8d0b8;B,8,36,22,37,403c34;B,8,40,22,40,8c8470;B,27,36,31,39,b4ac94;B,35,37,38,38,58c050" },
            { "bin", "D,18,13,9.5,26262a;D,18,13,4.5,b8bcc4;D,18,13,1.6,50545c;L,29,3,33,19,3,b06a34;B,26,2,32,5,b06a34;B,11,20,36,45,4a6c92;B,9,18,38,21,6a90b8;B,11,28,36,29,2e4866;B,11,37,36,38,2e4866;B,15,30,20,35,e8e0c8;B,16,32,19,32,d6281e" },
            { "bin0", "B,11,20,36,45,4a6c92;B,9,16,38,21,6a90b8;B,12,17,35,19,1a2430;B,11,28,36,29,2e4866;B,11,37,36,38,2e4866;B,15,30,20,35,e8e0c8;B,16,32,19,32,d6281e" },
            { "tracks", "B,5,9,20,14,c89030;B,4,13,43,41,d8a440;B,4,17,43,41,f4cc70;L,13,37,17,33,5,50545c;L,17,33,29,32,5,50545c;L,29,32,33,27,5,50545c;L,33,27,28,23,5,50545c;L,28,23,18,22,5,50545c;B,14,38,16,39,f4f4ec;B,19,35,21,35,f4f4ec;B,25,34,27,34,f4f4ec;B,32,30,34,31,f4f4ec;B,30,25,31,26,f4f4ec;B,22,24,24,24,f4f4ec;B,17,13,18,25,784c28;B,19,13,26,18,d6281e" },
            { "footage", "B,5,9,20,14,c89030;B,4,13,43,41,d8a440;B,4,17,43,41,f4cc70;D,17.5,24.5,4.2,383c46;D,26.5,24.5,4.2,383c46;D,17.5,24.5,1.4,a8acb4;D,26.5,24.5,1.4,a8acb4;B,12,28,31,38,383c46;B,15,31,21,35,8fe0da;B,26,30,28,32,d6281e;B,32,31,34,35,383c46;B,35,29,38,37,383c46" },
            { "dyno", "B,6,4,41,43,f4f4ec;B,11,8,12,36,50545c;B,11,35,37,36,50545c;B,14,15,37,15,c0c0c8;B,14,22,37,22,c0c0c8;B,14,29,37,29,c0c0c8;L,14,32,21,24,2,4a6c92;L,21,24,29,20,2,4a6c92;L,29,20,36,24,2,4a6c92;L,14,30,21,18,2,d6281e;L,21,18,29,11,2,d6281e;L,29,11,36,16,2,d6281e;B,11,39,26,40,848c98" },
            { "profile", "B,4,9,43,41,848c98;B,5,10,42,40,f4f4ec;B,5,10,42,14,4a6c92;B,8,18,22,36,8fc4e8;D,15,24.5,4.6,e8c8a0;B,10,31,20,36,d6281e;B,12,29.5,18,31,d6281e;B,11,19,19,22,403c34;B,26,18,39,20,50545c;B,26,24,36,25,c0c0c8;B,26,28,39,29,c0c0c8;B,26,32,34,33,c0c0c8;B,26,36,38,37,c0c0c8" },
            { "web", "D,17,10,6.4,ffcc24;L,17,20,11,42,9,ffcc24;L,16,32,32,19,8,ffcc24;L,19,29,32,42,8,ffcc24" },
            { "lol", "D,17,10,6.4,ffcc24;L,17,20,11,42,9,ffcc24;L,16,32,32,19,8,ffcc24;L,19,29,32,42,8,ffcc24" },
        };

        /// <summary>The small pictures' colours, by letter ("." is clear).</summary>
        const string Letters = "k000000wf8f8f4pece8d6g84848cd505058bd8d0b8t0a7c78yf4cc70od8a440rd6281en2458c0ca8c8f4e58a848s4a6c92l6a90b8Gecba28m784c28hc0c0c8Yffcc24";

        static readonly Dictionary<string, string> Small = new Dictionary<string, string>
        {
            { "map16", "................/kkkkk.kkkk.kkkk./kpppkkhhhkkpppk./kppppkhhhhkpppk./kpnppkhhrhkpppk./kpnnpkhrrrkpppk./kppnnkhhrhkppek./kpppnnhhrhkpeek./kppppnnhhhkpeek./kpeppknnhhkpppk./kpeepkhnnhkpppk./kpeepkhhnnkpppk./kppppkhhhnnpppk./kkkpkkhhhkknppk./...kk.kkkk.kkkk./................" },
            { "events16", "................/.kk............./.kmkkkkkkk....../.kmkkkwwwkkkkk../.kmkkkwwwkkkwwk./.kmwwwkkkwwwkkk./.kmwwwkkkwwwkkk./.kmkkkwwwkkkwwk./.kmkkkwwwkkkwwk./.kmwwwkkkwwwkkk./.kmkkkkkkkkkkkk./.kmk............/.kmk............/.kmk............/.kkk............/................" },
            { "ranks16", "................/...kkkkkkkkkk.../.kkkGGGGGGGGkkk./.kGkGwGGGGGGkGk./.kGkGwGGGGGGkGk./.kGkGwGGGGGGkGk./..kkkGGGGGGkkk../....kGGGGGGk..../.....kGGGGk...../......kGGk....../......kGGk....../.....kGGGGk...../....kkkkkkkk..../....kmmmmmmk..../....kkkkkkkk..../................" },
            { "herald16", "................/.kkkkkkkkkkkk.../.kwwwwwwwwwwkk../.kwkkkkkkkkwkhk./.kwkkkkkkkkwkhk./.kwwwwwwwwwwkhk./.kwccccwgggwkhk./.kwccccwwwwwkhk./.kwccccwgggwkhk./.kwwwwwwwwwwkhk./.kwggggwgggwkhk./.kwwwwwwwwwwkhk./.kwggggwgggwkhk./.kwwwwwwwwwwkkk./.kkkkkkkkkkkk.../................" },
            { "mine16", "................/..kkkkkkkkkkkk../..kbbbbbbbbbbk../..kbkkkkkkkkbk../..kbkttttttkbk../..kbktwttyykbk../..kbkttttyykbk../..kbkttttyykbk../..kbkkkkkkkkbk../..kbbbbbbbbebk../..kkkkkkkkkkkk../.kkkkkkkkkkkkkk./.kbkkkkkbbbbebk./.kbbbbbbbbbbbbk./.kkkkkkkkkkkkkk./................" },
            { "bin16", "................/....kkk...kk..../...kdddk.kmmk.../..kdhhhdk.kmk.../..kdhkhdk.kmk.../..kdhhhdk.kmk.../.kkkkkkkkkkkkkk./.kllllllllllllk./.kkkkkkkkkkkkkk./..kssssssssssk../..kkkkkkkkkkkk../..kspprsssssk.../..ksppssssssk.../..kkkkkkkkkkk.../..kssssssssk..../..kkkkkkkkkk...." },
            { "tracks16", "................/.kkkkk........../.koookk........./.koooookkkkkkkk./.kooooooooooook./.kyyyyyyyyyyyyk./.kyrrryyyyyyyyk./.kyrrrydddddyyk./.kymyydddyyddyk./.kymydddyyyyyyk./.kyyyydddddyyyk./.kyyyyyyydddyyk./.kyyyyyydddyyyk./.kyyyyydddyyyyk./.kkkkkkkkkkkkkk./................" },
            { "site16", "................/..kkkkkkkkk...../..kwwwwwwwkk..../..kwwwwwwwkhk.../..kwwwkkkkkkkk../..kwwkncccneek../..kwkneennceeek./..kwkneeencneek./..kwkccccccccck./..kwkneennneenk./..kwkneencneeek./..kwwkneencnek../..kwwwkkkkkkk.../..kwwwwwwwwwwk../..kkkkkkkkkkkk../................" },
            { "web16", "................/.....kkk......../....kYYYk......./....kYYYk......./.....kkk..kkk.../...kkkk..kYYk.../...kYYk.kYYk..../...kYYkkYYk...../...kYYYYYk....../..kYYYYYk......./..kYYkYYYk....../..kYYk.kYYk...../..kYYk..kYYk..../..kkkk..kkkk..../................/................" }, { "door16", "................/...kkkkkkkkkk.../...knnnkkGGGk.../...knnnkkGGGk.../...knnnkkGGGk.../...knnnkkGGGk.../...knnnkkGGGk.../...kkkkkkkkkk.../...kkkkkkkkwk.../...keeekkrrrk.../...keeekkrrrk.../...keeekkrrrk.../...keeekkrrrk.../...kkkkkkkkkk.../.hhhhhhhhhhhhhh./................" },
            { "footage16", "................/.kkkkk........../.koookk........./.koooookkkkkkkk./.kooooooooooook./.kyyyyyyyyyyyyk./.kykkkyykkkyyyk./.kykdkyykdkyyyk./.kykkkkkkkkykyk./.kykcckddrkkkyk./.kykcckddddkkyk./.kykddddddkkkyk./.kykkkkkkkkykyk./.kyyyyyyyyyyyyk./.kkkkkkkkkkkkkk./................" },
            { "profile16", "................/.kkkkkkkkkkkkkk./.kssssssssssssk./.kwwwwwwwwwwwwk./.kwcccccwwwwwwk./.kwcckccwgggwwk./.kwckpkcwwwwwwk./.kwckpkcwggggwk./.kwcckccwwwwwwk./.kwckrkcwgggwwk./.kwkrrrkwwwwwwk./.kwkrrrkwggggwk./.kwwwwwwwwwwwwk./.kkkkkkkkkkkkkk./................/................" },
            { "dyno16", "................/.kkkkkkkkkkkkkk./.kwwwwwwwwwwwwk./.kwkwwwwwwwwwwk./.kwkwwwwwwrrwwk./.kwkwwwwrrwwrwk./.kwkwwwrwwwwwwk./.kwkwwrwwwsswwk./.kwkwrwwsswwswk./.kwkrwwswwwwwwk./.kwkwsswwwwwwwk./.kwkswwwwwwwwwk./.kwkkkkkkkkkkwk./.kwwwwwwwwwwwwk./.kkkkkkkkkkkkkk./................" },
            { "cds16", "................/.....kkkkkk...../...kkhhhwwwkk.../..khhhhhwwwwhk../..khhhhhwwwhhk../.khhchhhwwhhhhk./.khcchhkkhhhhhk./.kcchhkwwkhhhhk./.khhhhkwwkhhyyk./.khhhhhkkhhyhhk./.khhhhwwhhhyhhk./..khhwwwhhhhhk../..khwwwwhhhhhk../...kkwwwhhhkk.../.....kkkkkk...../................" },
            { "sheet16", "................/...kkkkkkkk...../...kwwwwwwkk..../...kwggggwkhk.../...kwwwwwwkkkk../...kwggggggwwk../...kwwwwwwwwwk../...kwggggggwwk../...kwwwwwwwwwk../...kwgggggwwwk../...kwwwwwwwwwk../...kwggggwrrwk../...kwwwwwwrrwk../...kwwwwwwwwwk../...kkkkkkkkkkk../................" },
            { "note16", "................/..kkkkkkkkkkkk../.kwwwwwwwwwwwwk./.kwwwwwrrwwwwwk./.kwwwwwrrwwwwwk./.kwwwwwrrwwwwwk./.kwwwwwrrwwwwwk./.kwwwwwrrwwwwwk./.kwwwwwwwwwwwwk./.kwwwwwrrwwwwwk./.kwwwwwwwwwwwwk./..kkkkwwwkkkkk../.....kwwk......./.....kwk......../.....kk........./................" },
            { "lol16", "................/................/...kkkkkkkkkk.../..krrrrrrrrrrk../.krrkkkkkkkkrrk./.krrk.kkkk.krrk./.kkkkkrrrrkkkkk./....krrrrrrk..../...krrwwwwrrk.../...krwwkkwwrk.../..krrwkwwkwrrk../..krrwwkkwwrrk../..krrrwwwwrrrk../..krrrrrrrrrrk../..kkkkkkkkkkkk../................" },
        };

        /// <summary>White on clear, 10 x 10: tinted by whoever shows them.</summary>
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>
        {
            { "w_min", "........../........../........../........../........../........../........../.xxxxxxx../.xxxxxxx../.........." },
            { "w_max", "xxxxxxxxx./xxxxxxxxx./x.......x./x.......x./x.......x./x.......x./x.......x./x.......x./xxxxxxxxx./.........." },
            { "w_rest", "..xxxxxxx./..xxxxxxx./..x.....x./xxxxxxx.x./xxxxxxx.x./x.....xxx./x.....x.../x.....x.../xxxxxxx.../.........." },
            { "w_down", "........../........../........../xxxxxxxxx./.xxxxxxx../..xxxxx.../...xxx..../....x...../........../.........." },
            { "w_back", "........../....x...../...xx...../..xxx...../.xxxxxxxx./xxxxxxxxx./.xxxxxxxx./..xxx...../...xx...../....x....." },
            { "w_close", "........../xx.....xx./.xx...xx../..xx.xx.../...xxx..../...xxx..../..xx.xx.../.xx...xx../xx.....xx./.........." },
        };

        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public static bool Has(string id) => Big.ContainsKey(id) || Small.ContainsKey(id) || Glyphs.ContainsKey(id);

        static Color32 Hex(string s, int at) =>
            new Color32(byte.Parse(s.Substring(at, 2), NumberStyles.HexNumber), byte.Parse(s.Substring(at + 2, 2), NumberStyles.HexNumber),
                        byte.Parse(s.Substring(at + 4, 2), NumberStyles.HexNumber), 255);

        public static Texture2D Tex(string id)
        {
            if (cache.TryGetValue(id, out var have) && have != null) return have;
            Texture2D t = null;
            if (Big.TryGetValue(id, out string steps)) t = Draw(steps);
            else if (Small.TryGetValue(id, out string rows)) t = Rows(rows, false);
            else if (Glyphs.TryGetValue(id, out string g)) t = Rows(g, true);
            if (t != null) { t.name = "PcPix_" + id; cache[id] = t; }
            return t;
        }

        static Texture2D New(int n, Color32[] topDown, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var flipped = new Color32[n * n];
            for (int y = 0; y < n; y++) System.Array.Copy(topDown, y * n, flipped, (n - 1 - y) * n, n);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = wrap, hideFlags = HideFlags.DontSave };
            t.SetPixels32(flipped);
            t.Apply(false, false);
            return t;
        }

        static Texture2D Rows(string rows, bool glyph)
        {
            var r = rows.Split('/');
            int n = r.Length;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n && x < r[y].Length; x++)
                {
                    char c = r[y][x];
                    if (c == '.') continue;
                    if (glyph) { px[y * n + x] = new Color32(255, 255, 255, 255); continue; }
                    for (int k = 0; k + 6 < Letters.Length; k += 7)
                        if (Letters[k] == c) { px[y * n + x] = Hex(Letters, k + 1); break; }
                }
            return New(n, px);
        }

        static Texture2D Draw(string steps)
        {
            const int N = 48;
            var px = new Color32[N * N];
            void Box(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = Mathf.Max(0, y0); y <= y1 && y < N; y++)
                    for (int x = Mathf.Max(0, x0); x <= x1 && x < N; x++) px[y * N + x] = c;
            }
            foreach (var step in steps.Split(';'))
            {
                var a = step.Split(',');
                float F(int i) => float.Parse(a[i], CultureInfo.InvariantCulture);
                int I(int i) => int.Parse(a[i], CultureInfo.InvariantCulture);
                var c = Hex(a[a.Length - 1], 0);
                if (a[0] == "B") Box(I(1), I(2), I(3), I(4), c);
                else if (a[0] == "D")
                {
                    float cx = F(1), cy = F(2), r = F(3);
                    for (int y = 0; y < N; y++)
                        for (int x = 0; x < N; x++)
                            if ((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy) <= r * r) px[y * N + x] = c;
                }
                else if (a[0] == "L")
                {
                    int x0 = I(1), y0 = I(2), x1 = I(3), y1 = I(4), w = Mathf.CeilToInt(F(5)), n = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                    for (int i = 0; i <= n; i++)
                    {
                        float t = n == 0 ? 0f : i / (float)n;
                        int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t)), y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                        Box(x, y, x + w - 1, y + w - 1, c);
                    }
                }
            }
            bool On(int x, int y) => x >= 0 && y >= 0 && x < N && y < N && px[y * N + x].a > 0;
            var done = (Color32[])px.Clone();
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    if (!On(x, y))
                    {
                        if (On(x - 1, y) || On(x + 1, y) || On(x, y - 1) || On(x, y + 1)) done[y * N + x] = new Color32(0, 0, 0, 255);
                        continue;
                    }
                    var c = px[y * N + x];
                    if (!On(x - 1, y) || !On(x, y - 1)) done[y * N + x] = Color32.Lerp(c, new Color32(255, 255, 255, 255), 0.35f);
                    else if (!On(x + 1, y) || !On(x, y + 1)) done[y * N + x] = Color32.Lerp(c, new Color32(0, 0, 0, 255), 0.35f);
                }
            return New(N, done);
        }

        // ---------------- wallpapers ----------------

        // The first four indices are existing psx.pc.paper preferences.
        public const int Teal = 4, Hill = 5;
        public static readonly string[] Papers = { "PLAIN", "BRICK", "FLAGS", "ROAD", "TEAL", "HILL" };
        // A checkout with no local kit keeps the four built-in choices.
        public static int PaperCount => WindoorsKit.Teal == null ? Teal : WindoorsKit.Hill == null ? Hill : Papers.Length;
        public static int DefaultPaper => WindoorsKit.Teal != null ? Teal : 0;
        public static int PaperAt(int slot) => (slot + Teal) % PaperCount;
        public static bool IsPicture(int which) => which == Teal || which == Hill;

        // One centered copy. Crop the edges to the available desk above the task bar.
        public static Rect PictureUV(Texture texture, float width, float height)
        {
            float ratio = (width * texture.height) / (height * texture.width);
            float u = Mathf.Min(1f, ratio), v = Mathf.Min(1f, 1f / ratio);
            return new Rect((1f - u) * 0.5f, (1f - v) * 0.5f, u, v);
        }

        /// <summary>Full-colour picture, tintable 16 x 16 tile, or null for PLAIN.</summary>
        public static Texture2D Paper(int which)
        {
            if (which <= 0 || which >= Papers.Length) return null;
            if (which == Teal) return WindoorsKit.Teal;
            if (which == Hill) return WindoorsKit.Hill;
            string id = "paper" + which;
            if (cache.TryGetValue(id, out var have) && have != null) return have;
            const int N = 16;
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int v = 255;
                    if (which == 1) { int row = y / 8, xx = (x + (row == 1 ? 8 : 0)) % 16; v = y % 8 == 0 || xx == 0 ? 206 : y % 8 == 7 || xx == 15 ? 238 : 255; }
                    else if (which == 2) v = (x / 8 + y / 8) % 2 == 0 ? 255 : 226;
                    else { int h = (x * 73 + y * 151 + x * y * 37) % 23; v = h == 0 ? 206 : h == 1 || h == 7 ? 232 : 255; }
                    px[y * N + x] = new Color32((byte)v, (byte)v, (byte)v, 255);
                }
            var t = New(N, px, TextureWrapMode.Repeat);
            t.name = "PcPaper_" + which;
            cache[id] = t;
            return t;
        }
    }
}
