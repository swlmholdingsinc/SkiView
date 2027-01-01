using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// new-lakes-r1 look table (Colin, Dec 11 2026; Scott greenlit nightfire / glaciermirror / calderacove 9:30 PM CT via Karthik).
    /// Every value comes from Mamta's brief 02-colin-lighting-water-shaders.md (hex = sRGB as written there); values marked "tune" are
    /// Colin's paper values that Justin grades on the A/B plates (UNTUNED in engine until the scenes exist).
    /// Conditions: nightfire = Night Finals (default) / Twilight Dusk / Midnight Mist. glaciermirror + calderacove = Midday Sun (lake default,
    /// the brief's own grade) / Light Mist; Morning Glass + Golden Hour come from SkiViewTimeOfDay (-timeofday) on top of the lake default.
    /// Internal ids ("finals", "midday", ...) are log-only; players only ever see DisplayName().
    /// </summary>
    public static class SkiViewNewLakesTable
    {
        public const string Nightfire = "nightfire", Glacier = "glaciermirror", Caldera = "calderacove";
        public static readonly string[] Lakes = { Nightfire, Glacier, Caldera };

        public struct Look
        {
            public string cond;
            // sky
            public Color zen, mid, hor, ground, glow, sunDisc, cirrusCol; public float midH, glowS, glowW, glowSunBias, sunSize, sunBloom, sunBloomPow, cirrus, cirrusEl, cirrusW, stars, skyExposure;
            // key / ambient / fog
            public float keyK, keyInt, keyEl, shadowStr, fogDen; public Color ambSky, ambEq, ambGround, fogCol;
            // water (SkiView/Water material params only)
            public Color deep, shallow, reflTint; public float depthFade, sunSharp, ripple, glassyRipple, reflDistortMul, waveMul;
            // emissive / FX
            public float emisGain, buoyGlow, coneInt, coneLen, mistA, bandR, bandH; public Color coneCol, mistCol, fallBase, fallFoam;
            // skier-only rim (PC Med/High, no shadows)
            public Color rimCol; public float rimInt, rimEl;
        }

        public static Color H(int rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        public static bool IsNewLake(string id) => id == Nightfire || id == Glacier || id == Caldera;
        public static string[] Conditions(string lake) => lake == Nightfire ? new[] { "finals", "dusk", "midnight" } : new[] { "midday", "mist" };
        public static string DefaultCondition(string lake) => lake == Nightfire ? "finals" : "midday";
        /// <summary>Player-facing condition label. Clean English only (internal ids never reach UI).</summary>
        public static string DisplayName(string cond)
        {
            switch (cond)
            {
                case "finals": return "Night Finals";
                case "dusk": return "Twilight Dusk";
                case "midnight": return "Midnight Mist";
                case "mist": return "Light Mist";
                default: return "Midday Sun";
            }
        }
        public static string Normalize(string lake, string raw)
        {
            string v = (raw ?? "").Trim().ToLowerInvariant().Replace("-", "").Replace("_", "").Replace(" ", "");
            if (v == "nightfinals") v = "finals"; else if (v == "twilight" || v == "twilightdusk") v = "dusk"; else if (v == "midnightmist") v = "midnight";
            else if (v == "lightmist") v = "mist"; else if (v == "middaysun" || v == "midday" || v == "default") v = "midday";
            foreach (var c in Conditions(lake)) if (c == v) return c;
            return DefaultCondition(lake);
        }

        public static Look For(string lake, string cond)
        {
            if (lake == Nightfire) return NightfireLook(cond);
            if (lake == Glacier) return GlacierLook(cond);
            return CalderaLook(cond);
        }

        static Look NightfireLook(string cond)
        {
            var l = new Look
            {
                cond = "finals",
                zen = H(0x0B1226), mid = H(0x1A2744), hor = H(0x263554), ground = H(0x070B16), midH = 0.22f,
                glow = new Color(0.30f, 0.42f, 0.62f), glowS = 0.55f, glowW = 0.05f, glowSunBias = 0f,           // stadium rim glow (tune)
                sunDisc = Color.black, sunSize = 0.6f, sunBloom = 0f, sunBloomPow = 64f,                       // key is floodlights: no disc
                cirrusCol = Color.white, cirrus = 0f, cirrusEl = 0.3f, cirrusW = 0.16f, stars = 0.6f, skyExposure = 1f,
                keyK = 5600f, keyInt = 1.15f, keyEl = 38f, shadowStr = 0.85f,
                ambSky = H(0x1E325C), ambGround = Mul(H(0xFFB86C), 0.30f), ambEq = new Color(0.30f, 0.27f, 0.28f),  // brief hex; ground x0.30 gain (tune)
                fogCol = H(0x263554), fogDen = 0.0009f,
                deep = H(0x060D1A), shallow = H(0x0D1A2E), reflTint = new Color(0.94f, 0.97f, 0.95f),                // cyan-gold lean (tune)
                depthFade = 1.8f, sunSharp = 700f, ripple = 0.06f, glassyRipple = 0.10f, reflDistortMul = 1f, waveMul = 1f,
                emisGain = 4.0f, buoyGlow = 0.35f, coneInt = 0.55f, coneLen = 22f, coneCol = new Color(0.86f, 0.92f, 1.0f),
                mistCol = H(0x263554), mistA = 0f, bandR = 0f, bandH = 0f, fallBase = Color.clear, fallFoam = Color.white,
                rimCol = new Color(0.80f, 0.88f, 1.0f), rimInt = 0.70f, rimEl = 24f
            };
            if (cond == "dusk")
            {
                l.cond = cond; l.zen = H(0x141E3C); l.mid = H(0x33406A); l.hor = H(0x7A5A6A); l.glow = new Color(0.62f, 0.42f, 0.36f); l.glowS = 0.45f; l.glowW = 0.08f;
                l.stars = 0.15f; l.keyEl = 30f; l.keyInt = 1.0f; l.fogCol = H(0x4A4A62); l.fogDen = 0.0010f; l.emisGain = 2.6f; l.buoyGlow = 0.25f; l.coneInt = 0.35f;
            }
            else if (cond == "midnight")
            {
                l.cond = cond; l.zen = H(0x070C1A); l.mid = H(0x121C33); l.hor = H(0x1B2538); l.stars = 0.3f; l.glowS = 0.4f;
                l.fogCol = H(0x1B2538); l.fogDen = 0.0018f; l.keyInt = 1.05f; l.emisGain = 4.4f; l.buoyGlow = 0.40f; l.coneInt = 0.75f;
            }
            return l;
        }

        static Look GlacierLook(string cond)
        {
            var l = new Look
            {
                cond = "midday",
                zen = H(0x1D5FA8), mid = H(0x5C9FD6), hor = H(0xA9D6F0), ground = H(0x6E8CA0), midH = 0.18f,
                glow = new Color(0.80f, 0.90f, 0.98f), glowS = 0.18f, glowW = 0.05f, glowSunBias = 0.6f,
                sunDisc = new Color(1.2f, 1.16f, 1.10f), sunSize = 0.55f, sunBloom = 0.25f, sunBloomPow = 200f,
                cirrusCol = new Color(0.97f, 0.98f, 1.0f), cirrus = 0.55f, cirrusEl = 0.30f, cirrusW = 0.12f, stars = 0f, skyExposure = 1f,
                keyK = 5900f, keyInt = 1.45f, keyEl = 26f, shadowStr = 0.80f,
                ambSky = H(0x6B9FD4), ambEq = new Color(0.62f, 0.70f, 0.78f), ambGround = new Color(0.30f, 0.32f, 0.34f),
                fogCol = new Color(0.72f, 0.84f, 0.93f), fogDen = 0.0004f,
                deep = H(0x0F7E82), shallow = H(0x2EC4B6), reflTint = new Color(0.95f, 0.98f, 1.0f),
                depthFade = 2.4f, sunSharp = 1800f, ripple = 0.035f, glassyRipple = 0.04f, reflDistortMul = 0.45f, waveMul = 0.4f,   // mirror-calm glass
                emisGain = 0.6f, buoyGlow = 0f, coneInt = 0f, coneLen = 0f, coneCol = Color.black,
                mistCol = new Color(0.70f, 0.82f, 0.92f), mistA = 0.32f, bandR = 880f, bandH = 110f,                 // valley mist band at the peak-ring base
                fallBase = new Color(0.66f, 0.86f, 0.88f, 0.60f), fallFoam = new Color(0.96f, 0.99f, 1.0f),
                rimCol = new Color(0.85f, 0.92f, 1.0f), rimInt = 0.45f, rimEl = 20f
            };
            if (cond == "mist") { l.cond = cond; l.fogDen = 0.0011f; l.mistA = 0.50f; l.keyInt = 1.15f; l.cirrus = 0.2f; l.skyExposure = 0.95f; l.emisGain = 0.9f; l.shadowStr = 0.6f; }
            return l;
        }

        static Look CalderaLook(string cond)
        {
            var l = new Look
            {
                cond = "midday",
                zen = H(0x2C5E8A), mid = H(0x6E8FA6), hor = H(0xF7B267), ground = H(0x3A3430), midH = 0.16f,
                glow = new Color(1.0f, 0.62f, 0.32f), glowS = 0.45f, glowW = 0.08f, glowSunBias = 2.5f,             // volcanic rim haze toward the sun
                sunDisc = new Color(1.4f, 1.09f, 0.70f), sunSize = 0.7f, sunBloom = 0.6f, sunBloomPow = 48f,
                cirrusCol = Color.white, cirrus = 0f, cirrusEl = 0.3f, cirrusW = 0.16f, stars = 0f, skyExposure = 1f,
                keyK = 4200f, keyInt = 1.5f, keyEl = 19f, shadowStr = 0.75f,
                ambSky = new Color(0.36f, 0.48f, 0.62f), ambEq = new Color(0.62f, 0.52f, 0.40f), ambGround = H(0x1E4D42),
                fogCol = new Color(0.86f, 0.70f, 0.52f), fogDen = 0.0006f,
                deep = H(0x094D44), shallow = H(0x22C7A9), reflTint = new Color(1.0f, 0.95f, 0.86f),
                depthFade = 2.0f, sunSharp = 900f, ripple = 0.07f, glassyRipple = 0.10f, reflDistortMul = 1f, waveMul = 1f,
                emisGain = 0.5f, buoyGlow = 0f, coneInt = 0f, coneLen = 0f, coneCol = Color.black,
                mistCol = new Color(0.95f, 0.76f, 0.56f), mistA = 0.28f, bandR = 620f, bandH = 140f,                // warm caldera rim haze band
                fallBase = new Color(0.62f, 0.84f, 0.80f, 0.60f), fallFoam = new Color(1.0f, 0.96f, 0.88f),          // warmer golden-hour foam
                rimCol = new Color(1.0f, 0.72f, 0.45f), rimInt = 0.70f, rimEl = 14f
            };
            if (cond == "mist") { l.cond = cond; l.fogDen = 0.0012f; l.mistA = 0.45f; l.keyInt = 1.2f; l.glowS = 0.3f; l.skyExposure = 0.95f; l.emisGain = 0.8f; l.shadowStr = 0.55f; }
            return l;
        }
    }
}
