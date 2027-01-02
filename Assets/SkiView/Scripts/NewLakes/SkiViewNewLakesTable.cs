using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// new-lakes-r1 look table (Colin, Dec 11 2026; look9b3 tuned Jan 2 2027 for nightfire / glaciermirror / calderacove).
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
            public Color deep, shallow, reflTint; public float depthFade, sunSharp, ripple, glassyRipple, reflDistortMul, waveMul, reflMax, sunSpec;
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
                zen = H(0x070E24), mid = H(0x14244A), hor = H(0x283E68), ground = H(0x0A1224), midH = 0.24f,
                glow = new Color(0.55f, 0.44f, 0.30f), glowS = 0.55f, glowW = 0.07f, glowSunBias = 0f,
                sunDisc = new Color(1.15f, 1.24f, 1.40f), sunSize = 1.20f, sunBloom = 0.42f, sunBloomPow = 64f,
                cirrusCol = new Color(0.45f, 0.58f, 0.80f), cirrus = 0.0f, cirrusEl = 0.32f, cirrusW = 0.16f, stars = 0.92f, skyExposure = 1.08f,
                keyK = 5400f, keyInt = 0.92f, keyEl = 34f, shadowStr = 0.80f,
                ambSky = H(0x1E3664), ambGround = Mul(H(0xFFA040), 0.36f), ambEq = new Color(0.24f, 0.24f, 0.28f),
                fogCol = H(0x1E3054), fogDen = 0.00072f,
                deep = H(0x0B2442), shallow = H(0x1B547C), reflTint = new Color(1.0f, 0.90f, 0.72f),
                depthFade = 1.35f, sunSharp = 85f, ripple = 0.055f, glassyRipple = 0.08f, reflDistortMul = 0.9f, waveMul = 0.9f,
                reflMax = 0.68f, sunSpec = 2.40f,
                emisGain = 3.2f, buoyGlow = 0.45f, coneInt = 0.16f, coneLen = 15f, coneCol = new Color(1.0f, 0.90f, 0.72f),
                mistCol = H(0x283E68), mistA = 0f, bandR = 0f, bandH = 0f, fallBase = Color.clear, fallFoam = Color.white,
                rimCol = new Color(0.85f, 0.90f, 1.0f), rimInt = 0.75f, rimEl = 24f
            };
            if (cond == "dusk")
            {
                l.cond = cond; l.zen = H(0x141E3C); l.mid = H(0x33406A); l.hor = H(0x7A5A6A); l.glow = new Color(0.62f, 0.42f, 0.36f); l.glowS = 0.45f; l.glowW = 0.08f;
                l.stars = 0.25f; l.keyEl = 30f; l.keyInt = 1.1f; l.fogCol = H(0x4A4A62); l.fogDen = 0.0009f; l.emisGain = 2.6f; l.buoyGlow = 0.30f; l.coneInt = 0.14f;
            }
            else if (cond == "midnight")
            {
                l.cond = cond; l.zen = H(0x060B18); l.mid = H(0x101C36); l.hor = H(0x1D2E4C); l.stars = 0.6f; l.glowS = 0.4f;
                l.fogCol = H(0x1B2538); l.fogDen = 0.0014f; l.keyInt = 1.10f; l.emisGain = 3.8f; l.buoyGlow = 0.45f; l.coneInt = 0.22f;
            }
            return l;
        }

        static Look GlacierLook(string cond)
        {
            var l = new Look
            {
                cond = "midday",
                zen = H(0x164E96), mid = H(0x5296D2), hor = H(0xBEE0F6), ground = H(0x5B7A92), midH = 0.18f,
                glow = new Color(0.82f, 0.91f, 0.98f), glowS = 0.20f, glowW = 0.06f, glowSunBias = 0.6f,
                sunDisc = new Color(1.2f, 1.16f, 1.10f), sunSize = 0.55f, sunBloom = 0.25f, sunBloomPow = 200f,
                cirrusCol = new Color(0.97f, 0.98f, 1.0f), cirrus = 0.52f, cirrusEl = 0.30f, cirrusW = 0.13f, stars = 0f, skyExposure = 1.0f,
                keyK = 5900f, keyInt = 1.48f, keyEl = 28f, shadowStr = 0.80f,
                ambSky = H(0x6B9FD4), ambEq = new Color(0.64f, 0.72f, 0.80f), ambGround = new Color(0.32f, 0.36f, 0.40f),
                fogCol = new Color(0.70f, 0.83f, 0.93f), fogDen = 0.00062f,
                deep = H(0x0B566A), shallow = H(0x46C4BE), reflTint = new Color(0.96f, 0.99f, 1.0f),
                depthFade = 1.35f, sunSharp = 1500f, ripple = 0.018f, glassyRipple = 0.022f, reflDistortMul = 0.24f, waveMul = 0.22f,
                reflMax = 0.76f, sunSpec = 1.35f,
                emisGain = 0.6f, buoyGlow = 0f, coneInt = 0f, coneLen = 0f, coneCol = Color.black,
                mistCol = new Color(0.72f, 0.84f, 0.94f), mistA = 0.48f, bandR = 700f, bandH = 155f,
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
                zen = H(0x1E4E7A), mid = H(0x5A86A6), hor = H(0xE8A86C), ground = H(0x282624), midH = 0.17f,
                glow = new Color(1.0f, 0.68f, 0.38f), glowS = 0.42f, glowW = 0.08f, glowSunBias = 2.2f,
                sunDisc = new Color(1.35f, 1.08f, 0.72f), sunSize = 0.7f, sunBloom = 0.55f, sunBloomPow = 54f,
                cirrusCol = new Color(1.0f, 0.90f, 0.78f), cirrus = 0.0f, cirrusEl = 0.26f, cirrusW = 0.15f, stars = 0f, skyExposure = 1.0f,
                keyK = 4500f, keyInt = 1.52f, keyEl = 22f, shadowStr = 0.76f,
                ambSky = new Color(0.38f, 0.52f, 0.66f), ambEq = new Color(0.60f, 0.54f, 0.44f), ambGround = H(0x1F4A3A),
                fogCol = new Color(0.68f, 0.63f, 0.58f), fogDen = 0.00060f,
                deep = H(0x0B3D50), shallow = H(0x1E8A8E), reflTint = new Color(1.0f, 0.95f, 0.88f),
                depthFade = 1.70f, sunSharp = 760f, ripple = 0.055f, glassyRipple = 0.085f, reflDistortMul = 0.85f, waveMul = 0.85f,
                reflMax = 0.56f, sunSpec = 1.30f,
                emisGain = 0.5f, buoyGlow = 0f, coneInt = 0f, coneLen = 0f, coneCol = Color.black,
                mistCol = new Color(0.84f, 0.72f, 0.60f), mistA = 0.42f, bandR = 520f, bandH = 175f,
                fallBase = new Color(0.62f, 0.84f, 0.80f, 0.60f), fallFoam = new Color(1.0f, 0.96f, 0.88f),
                rimCol = new Color(1.0f, 0.74f, 0.48f), rimInt = 0.70f, rimEl = 14f
            };
            if (cond == "mist") { l.cond = cond; l.fogDen = 0.0012f; l.mistA = 0.45f; l.keyInt = 1.2f; l.glowS = 0.3f; l.skyExposure = 0.95f; l.emisGain = 0.8f; l.shadowStr = 0.55f; }
            return l;
        }
    }
}
