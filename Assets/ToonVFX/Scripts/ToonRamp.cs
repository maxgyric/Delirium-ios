using UnityEngine;

namespace ToonVfx
{
    /// <summary>Colour logic of the style: 5 heat rows x 4 tones, shadows change HUE, not only brightness.</summary>
    public static class ToonRamp
    {
        public enum Look { Green, Fire, Magenta, FromColor }

        // rows: cold smoke -> white heat. columns: shadow, mid, light, highlight
        static readonly int[] GreenHex = {
            0x0b3f49, 0x13685a, 0x48b57c, 0xb2f0b4,  0x0a4f45, 0x118a4b, 0x3ccb58, 0xb0f790,  0x0b7f3a, 0x22bd3a, 0x74ea39, 0xd2ff84,
            0x2fa322, 0x93e61c, 0xd3ff3a, 0xf6ffb8,  0xb4ee2a, 0xe2ff74, 0xf8ffca, 0xffffff };
        static readonly int[] FireHex = {
            0x5b2340, 0x963c4f, 0xe47d70, 0xfac8a5,  0x7b1e35, 0xb02d30, 0xe0563a, 0xffab78,  0xa8201f, 0xd6421c, 0xf87e0e, 0xffc25a,
            0xe0560f, 0xfa9a12, 0xfac323, 0xfdeea5,  0xfac323, 0xfde070, 0xfff6cc, 0xffffff };
        static readonly int[] MagentaHex = {
            0x483561, 0x6a437d, 0xa878c4, 0xdcbcf0,  0x5e2f78, 0x93509f, 0xc987d6, 0xf0c4f7,  0x8c2a86, 0xc8399f, 0xf268d6, 0xffb8f4,
            0xc22a92, 0xf059d6, 0xf892f3, 0xffd9fb,  0xf46ade, 0xfba6f2, 0xffdffb, 0xffffff };

        // saturation, value and hue offset (-1 = towards blue-violet, +1 = towards yellow) of every cell
        static readonly float[] S = { .85f,.82f,.60f,.26f, .87f,.88f,.70f,.42f, .91f,.82f,.76f,.48f, .79f,.88f,.77f,.28f, .82f,.55f,.21f,0f };
        static readonly float[] V = { .29f,.41f,.71f,.94f, .31f,.54f,.80f,.97f, .50f,.74f,.92f,1f, .64f,.90f,1f,1f, .93f,1f,1f,1f };
        static readonly float[] Q = { -.52f,-.35f,-.17f,.06f, -.36f,-.18f,-.05f,.36f, -.15f,-.02f,.38f,.64f, .17f,.60f,.77f,.85f, .70f,.78f,.85f,.85f };

        public static Color[] Get(Look look, Color baseColor)
        {
            if (look == Look.FromColor) return FromColor(baseColor);
            int[] hex = look == Look.Fire ? FireHex : look == Look.Magenta ? MagentaHex : GreenHex;
            var c = new Color[20];
            for (int i = 0; i < 20; i++) c[i] = new Color((hex[i] >> 16 & 255) / 255f, (hex[i] >> 8 & 255) / 255f, (hex[i] & 255) / 255f, 1f);
            return c;
        }

        /// <summary>Whole palette from one colour. Shadows drift to blue-violet, lights to yellow, by the short way round.</summary>
        public static Color[] FromColor(Color baseColor)
        {
            float h, s, v; Color.RGBToHSV(baseColor, out h, out s, out v);
            float cool = Mathf.Clamp(Turn(h, .70f), -.20f, .20f), warm = Mathf.Clamp(Turn(h, .16f), -.17f, .17f), k = Mathf.Min(1f, s / .8f);
            var c = new Color[20];
            for (int i = 0; i < 20; i++) c[i] = Color.HSVToRGB(Mathf.Repeat(h + (Q[i] < 0 ? -Q[i] * cool : Q[i] * warm), 1f), S[i] * k, V[i]);
            return c;
        }
        static float Turn(float from, float to) { return Mathf.Repeat(to - from + .5f, 1f) - .5f; }

        /// <summary>Shader arrays are not colour-managed by Unity, so convert here.</summary>
        public static Vector4[] ToShader(Color[] ramp)
        {
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var o = new Vector4[20];
            for (int i = 0; i < 20; i++) o[i] = linear ? ramp[i].linear : ramp[i];
            return o;
        }
    }
}
