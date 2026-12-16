using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// The pixel and ray work of AssetStandard.cs: what the maker gave (a glTF's own pictures, Unity's material, the sheets lying beside the
// model), the game's three sheets made from it, and the shade baked by rays. Everything is worked in display values 0-1, row 0 at the bottom.
public static partial class AssetStandard
{
    class Pic { public int w, h; public Color32[] px; }

    partial class Job
    {
        // ------------------------------------------------------------------------------------ the surface
        static readonly string[] MetalWords = { "metal", "steel", "iron", "chrome", "alumin", "barrel", "bolt", "receiver", "rim", "engine", "rail" }, GlassWords = { "glass", "windshield", "windscreen", "window", "lens", "زجاج" };
        Material Surface(Material m, List<(Renderer r, int sub)> use, Rays rays, float scale)
        {
            var s = Find(m); string nm = Safe(m.name.Replace(" (Instance)", "")); if (nm.Length < 2) nm = name; string one = nm; for (int i = 2; !names.Add(nm.ToLowerInvariant()); i++) nm = one + "_" + i;
            string low = nm.ToLowerInvariant(), file = $"{dir}/{nm}";
            var o = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = nm };
            if (GlassWords.Any(low.Contains) && (s.alpha == 2 || s.baseMap == null || s.col.a < 0.95f))
            {
                // the game's car glass
                Clear(o); o.SetColor("_BaseColor", new Color(0.09f, 0.13f, 0.15f, 0.62f)); o.SetFloat("_Metallic", 0.12f); o.SetFloat("_Smoothness", 0.94f);
                AssetDatabase.CreateAsset(o, file + ".mat"); L($"material {nm}: glass, as the game's cars'"); return o;
            }

            // its faces on the sheet, and the sheet's size: the source's own, 1K at the least, 4K at the most
            var cover = new Cover(use); bool own = cover.Baked, person = k.name == "person";
            int big = new[] { s.baseMap, s.normal, s.mr, s.rough, s.metal }.Max(Wide), S = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(1, big * 3 / 4)), k.minSheet, k.maxSheet); if (big == 0 && !own) S = 1024;
            int N = S * S; L($"material {nm}: {(big == 0 ? "no sheets came with it" : $"its sheets {big} px")} -> {S} px; {cover.Says}");

            // -- colour
            var R = new float[N]; var G = new float[N]; var B = new float[N]; float[] A = null; var c0 = new Color(Mathf.LinearToGammaSpace(s.col.r), Mathf.LinearToGammaSpace(s.col.g), Mathf.LinearToGammaSpace(s.col.b));
            if (s.baseMap != null) { var q = Fit(s.baseMap, S); if (s.alpha > 0) A = q[3]; Parallel.For(0, N, i => { R[i] = q[0][i] * c0.r; G[i] = q[1][i] * c0.g; B[i] = q[2][i] * c0.b; }); }
            else { var rnd = Noise(S); Parallel.For(0, N, i => { float g = 1f + 0.05f * rnd[i]; R[i] = c0.r * g; G[i] = c0.g * g; B[i] = c0.b * g; }); }
            var mask = own ? cover.Mask(S) : null; var lum = Lum(R, G, B); Stats(lum, R, G, B, mask, out float p1, out float p50, out float p99, out float sat, out float sd);
            // where it stands against the game's finished sheets: the middle moved into the kind's range, then the two ends
            float gain = Mathf.Clamp(p50 < k.midMin ? k.midMin / Mathf.Max(p50, 0.02f) : p50 > k.midMax ? k.midMax / p50 : 1f, 0.5f, 2.2f), mid = p50 * gain, hi = p99 * gain, lo = p1 * gain;
            float top = hi > k.white ? Mathf.Max(k.white, Mathf.Min(hi, mid + 0.03f)) : hi, bot = lo < k.black ? Mathf.Min(k.black, mid * 0.6f) : lo;
            float upK = hi - mid > 1e-3f ? (top - mid) / (hi - mid) : 1f, downK = mid - lo > 1e-3f ? (mid - bot) / (mid - lo) : 1f, satK = sat > k.saturationMax ? k.saturationMax / sat : 1f, clear = s.baseMap != null && sd < 0.1f ? k.clarity * Mathf.Clamp01((0.1f - sd) / 0.06f) : 0f;
            var wide = Blur(lum, S, Mathf.Max(2, S / 64)); var near = Blur(lum, S, Mathf.Max(1, S / 512));

            // -- relief: its own normals (their grain filtered, their edges kept), or drawn from the colour
            float[] nx, ny; string relief;
            if (s.normal != null)
            {
                var q = Fit(s.normal, S); nx = q[0]; ny = q[1]; var a = nx; var b = ny; Parallel.For(0, N, i => { a[i] = a[i] * 2f - 1f; b[i] = b[i] * 2f - 1f; });
                float grain = Polish(nx, ny, S); relief = $"its own normals, grain {grain:F3}{(grain > 0.02f ? " filtered" : "")}";
            }
            else
            {
                nx = new float[N]; ny = new float[N]; var a = nx; var b = ny; var h = new float[N]; float amp = k.reliefFromColour * S / 1024f;
                Parallel.For(0, N, i => h[i] = near[i] - wide[i] + 0.5f * (lum[i] - near[i])); h = Blur(h, S, Mathf.Max(1, S / 2048));
                Parallel.For(0, S, y => { for (int x = 0; x < S; x++) { int i = y * S + x; a[i] = Mathf.Clamp((h[y * S + (x + S - 1) % S] - h[y * S + (x + 1) % S]) * amp, -0.7f, 0.7f); b[i] = Mathf.Clamp((h[(y + S - 1) % S * S + x] - h[(y + 1) % S * S + x]) * amp, -0.7f, 0.7f); } });
                relief = s.baseMap != null ? "drawn from the colour (it had no normals)" : "flat (nothing to draw it from)";
            }
            // ridges (+) and cavities (-), from how the relief opens and closes
            var cv = new float[N]; Parallel.For(0, S, y => { for (int x = 0; x < S; x++) cv[y * S + x] = nx[y * S + (x + 1) % S] - nx[y * S + (x + S - 1) % S] + ny[(y + 1) % S * S + x] - ny[(y + S - 1) % S * S + x]; });
            cv = Blur(cv, S, Mathf.Max(1, S / 1024)); float unit = Mathf.Max(0.02f, 5f * Mean(cv, mask, true));

            // -- the shade of its own shape
            var ao = own ? cover.Shade(rays, Mathf.Min(S, 1024), k.aoReach / scale, S) : null; float aoMean = ao != null ? Mean(ao, mask, false) : 1f; var occ = s.occ != null ? Fit(s.occ, S)[0] : null;

            // -- metal and polish: from its sheets, else from what its name says and a little from its colour
            var mr = s.mr != null ? Fit(s.mr, S) : null; var mtl = s.metal != null ? Fit(s.metal, S)[0] : null; bool gloss = s.rough == null && s.gloss != null; var rgh = s.rough != null ? Fit(s.rough, S)[0] : gloss ? Fit(s.gloss, S)[0] : null;
            bool metalName = MetalWords.Any(low.Contains); float met0 = s.met >= 0f ? s.met : metalName ? 0.8f : 0f, mf = s.met >= 0f ? s.met : 1f, rf = s.smooth >= 0f ? 1f - s.smooth : 1f, half = s.smooth >= 0f ? s.smooth : (k.smoothMin + k.smoothMax) * 0.5f;
            var M = new float[N]; var P = new float[N];
            Parallel.For(0, N, i =>
            {
                M[i] = Mathf.Clamp01(mr != null ? mr[2][i] * mf : mtl != null ? mtl[i] : met0);
                P[i] = Mathf.Clamp01(mr != null ? 1f - mr[1][i] * rf : rgh != null ? (gloss ? rgh[i] : 1f - rgh[i]) : half + (near[i] - wide[i]) * 0.5f);
            });
            // (a polish outside the kind's range is moved into it, its own variation kept)
            float s2 = Percentile(P, mask, 0.02f), s98 = Percentile(P, mask, 0.98f), range = s98 - s2, sLo, sHi;
            if (range < 0.01f) sLo = sHi = Mathf.Clamp(s2, k.smoothMin, k.smoothMax); else { sHi = Mathf.Clamp(s98, k.smoothMin + 0.03f, k.smoothMax); sLo = Mathf.Clamp(s2, k.smoothMin, sHi - Mathf.Min(range, 0.03f)); }
            float sk = range < 0.01f ? 0f : (sHi - sLo) / range;

            // -- put together
            var outB = new Color32[N]; var outN = new Color32[N]; var outM = new Color32[N];
            Parallel.For(0, N, i =>
            {
                float l = lum[i], u = (l + clear * 1.5f * (l - wide[i])) * gain, want = u >= mid ? mid + (u - mid) * upK : mid - (mid - u) * downK, g = l > 1e-3f ? Mathf.Max(want, 0f) / l : gain, ridge = Mathf.Clamp(cv[i] / unit, -1f, 1f), pit = Mathf.Max(0f, -ridge), shade = ao != null ? Mathf.Lerp(1f, ao[i], k.aoStrength) : 1f - 0.5f * pit;
                if (occ != null) shade = Mathf.Min(shade, occ[i]);
                // (the fine dark lines a little deeper, and the corners the rays found: what nothing reaches keeps its dirt. The men's skin
                //  shader takes no occlusion sheet: a part of theirs goes into the colour)
                float dark = (1f - k.cavity * pit) * (1f - k.cavity * 0.6f * (1f - shade)) * (person ? Mathf.Lerp(1f, shade, 0.35f) : 1f);
                float worn = k.edgeWear * Mathf.Clamp01(ridge * 1.4f - 0.5f) * Mathf.Clamp01((shade - 0.45f) * 2f) * Mathf.Clamp01(M[i] * 2f + (metalName ? 1f : 0.35f));
                float r = R[i] * g, gg = G[i] * g, b = B[i] * g, ll = 0.2126f * r + 0.7152f * gg + 0.0722f * b;
                outB[i] = new Color32(B8((ll + (r - ll) * satK) * dark + worn), B8((ll + (gg - ll) * satK) * dark + worn), B8((ll + (b - ll) * satK) * dark + worn), A != null ? B8(A[i]) : (byte)255);
                float x = nx[i], y = ny[i], z = Mathf.Sqrt(Mathf.Max(0.04f, 1f - x * x - y * y)), inv = 0.5f / Mathf.Sqrt(x * x + y * y + z * z); outN[i] = new Color32(B8(x * inv + 0.5f), B8(y * inv + 0.5f), B8(z * inv + 0.5f), 255);
                outM[i] = new Color32(B8(M[i]), B8(shade), 0, B8(Mathf.Clamp(sLo + (P[i] - s2) * sk, k.smoothMin, k.smoothMax) - 0.05f * pit - 0.05f * (1f - shade) + worn));
            });
            L($"  colour: black {p1:F2}, middle {p50:F2}, white {p99:F2}, saturation {sat:F2} -> black {bot:F2}, middle {mid:F2}, white {top:F2}, saturation {sat * satK:F2}{(clear > 0f ? $", clarity +{clear:F2}" : "")}");
            L($"  relief: {relief}; shade: {(ao != null ? $"baked by rays to {k.aoReach} m, mean {aoMean:F2}" : "from its own cavities (its sheet repeats, so a bake cannot lie on it)")}{(occ != null ? ", with the one it came with" : "")}");
            L($"  polish: {s2:F2}..{s98:F2} -> {sLo:F2}..{sHi:F2}; metal {(mr != null || mtl != null ? $"from its sheet, mean {Mean(M, mask, false):F2}" : met0.ToString("F2"))}");

            var tb = Save(file + "_base.png", outB, S, 0, s.alpha > 0); var tn = Save(file + "_normal.png", outN, S, 1, false); var ts = Save(file + "_ms.png", outM, S, 2, true);
            o.SetTexture("_BaseMap", tb); o.SetTexture("_BumpMap", tn); o.SetTexture("_MetallicGlossMap", ts); o.SetColor("_BaseColor", Color.white); o.SetFloat("_Metallic", 1f); o.SetFloat("_Smoothness", 1f); o.SetFloat("_BumpScale", 1f);
            o.EnableKeyword("_NORMALMAP"); o.EnableKeyword("_METALLICSPECGLOSSMAP"); o.enableInstancing = true; o.SetTextureScale("_BaseMap", s.tile); o.SetTextureOffset("_BaseMap", s.offset);
            if (!person) { o.SetTexture("_OcclusionMap", ts); o.SetFloat("_OcclusionStrength", 0.9f); o.EnableKeyword("_OCCLUSIONMAP"); }
            var det = person || s.alpha == 2 || string.IsNullOrEmpty(k.detail) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(k.detail);
            if (det)
            {
                // the second normal, at its real size on this model
                float perMetre = cover.UvPerUnit / scale, every = perMetre > 0f ? Mathf.Clamp(Mathf.Round(1f / (perMetre * k.detailEvery)), 1f, 64f) : 16f;
                o.SetTexture("_DetailNormalMap", det); o.SetFloat("_DetailNormalMapScale", k.detailScale); o.SetFloat("_DetailAlbedoMapScale", 1f); o.SetTextureScale("_DetailAlbedoMap", s.tile * every); o.EnableKeyword("_DETAIL_MULX2"); L($"  second normal: {det.name}, {every:F0} times over the sheet");
            }
            if (s.alpha == 1) { o.SetFloat("_AlphaClip", 1f); o.SetFloat("_Cutoff", s.cut); o.EnableKeyword("_ALPHATEST_ON"); o.SetFloat("_Cull", 0f); o.renderQueue = (int)RenderQueue.AlphaTest; o.SetOverrideTag("RenderType", "TransparentCutout"); }
            if (s.alpha == 2) Clear(o);
            if (s.emis != null && s.emit.maxColorComponent > 0.01f)
            {
                var e = Fit(s.emis, S); var oe = new Color32[N]; float most = 0f; for (int i = 0; i < N; i++) { oe[i] = new Color32(B8(e[0][i]), B8(e[1][i]), B8(e[2][i]), 255); most = Mathf.Max(most, e[0][i] + e[1][i] + e[2][i]); }
                if (most > 0.1f) { o.SetTexture("_EmissionMap", Save(file + "_glow.png", oe, S, 0, false)); o.SetColor("_EmissionColor", s.emit); o.EnableKeyword("_EMISSION"); o.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; L("  its own glow kept"); }
            }
            AssetDatabase.CreateAsset(o, file + ".mat"); return o;
        }
        static void Clear(Material o)
        {
            o.SetFloat("_Surface", 1f); o.SetFloat("_Blend", 0f); o.SetFloat("_ZWrite", 0f); o.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); o.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); o.SetFloat("_SrcBlendAlpha", 1f); o.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            o.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); o.SetOverrideTag("RenderType", "Transparent"); o.SetShaderPassEnabled("DepthOnly", false); o.renderQueue = (int)RenderQueue.Transparent;
        }

        // as the game's own: the whole sheet kept, with the mip levels the quality menu steps down through (HD a quarter, FHD a half, 2K and 4K
        // whole), BC7, sharp at a grazing angle. role 0 colour, 1 normals, 2 numbers
        static Texture2D Save(string p, Color32[] px, int S, int role, bool alpha)
        {
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false, role > 0); t.SetPixels32(px); File.WriteAllBytes(p, t.EncodeToPNG()); Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(p); var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.textureType = role == 1 ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = role == 0; ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None; ti.alphaIsTransparency = role == 0 && alpha;
            ti.maxTextureSize = S; ti.mipmapEnabled = true; ti.ignoreMipmapLimit = false; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        // ------------------------------------------------------------------------------------ what the maker gave
        Src Find(Material m)
        {
            if (gltf != null)
            {
                string n = m.name.Replace(" (Instance)", ""); if (gltf.TryGetValue(n, out var g)) return g; if (gltf.Count == 1) return gltf.Values.First();
                L($"  ({n} is not in the file by that name: read from Unity's material)");
            }
            var s = new Src { name = m.name };
            Pic T(bool linear, params string[] ps) { foreach (var p in ps) if (m.HasProperty(p) && m.GetTexture(p) is Texture2D t && t) return Read(t, linear); return null; }
            s.baseMap = T(false, "_BaseMap", "_MainTex", "baseColorTexture"); s.normal = T(true, "_BumpMap", "normalTexture"); s.mr = T(true, "metallicRoughnessTexture"); s.occ = T(true, "_OcclusionMap", "occlusionTexture"); s.emis = T(false, "_EmissionMap", "emissiveTexture");
            foreach (var p in new[] { "_BaseColor", "_Color", "baseColorFactor" }) if (m.HasProperty(p)) { s.col = p == "baseColorFactor" ? m.GetColor(p) : m.GetColor(p).linear; break; }
            if (s.mr == null && m.HasProperty("_Metallic") && m.GetFloat("_Metallic") > 0f) s.met = m.GetFloat("_Metallic");
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor")) s.emit = m.GetColor("_EmissionColor");
            if (m.renderQueue >= 3000 || s.col.a < 0.95f) s.alpha = 2; else if (m.IsKeywordEnabled("_ALPHATEST_ON")) s.alpha = 1;
            if (m.HasProperty("_BaseMap")) { s.tile = m.GetTextureScale("_BaseMap"); s.offset = m.GetTextureOffset("_BaseMap"); }
            Beside(s, m.name); return s;
        }
        // the sheets laid beside the model (or in "textures" beside it), known by their names
        static readonly (string role, string[] words)[] Roles =
        {
            ("normal", new[] { "normal", "normals", "nrm", "nor", "norm", "bump" }), ("mr", new[] { "metallicroughness", "orm", "arm" }), ("rough", new[] { "roughness", "rough", "rgh" }), ("gloss", new[] { "glossiness", "gloss", "smoothness" }),
            ("metal", new[] { "metallic", "metalness", "metal", "mtl" }), ("occ", new[] { "ambientocclusion", "occlusion", "ao" }), ("emis", new[] { "emissive", "emission", "emit" }), ("base", new[] { "basecolor", "basecolour", "base", "albedo", "diffuse", "diff", "color", "colour", "col", "texture" }),
        };
        static readonly string[] PicExt = { ".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".psd", ".bmp" };
        void Beside(Src s, string mat)
        {
            string here = Path.GetDirectoryName(path), me = Safe(mat).ToLowerInvariant(), self = name.ToLowerInvariant(); var found = new List<(string f, string role, int like)>();
            foreach (var d in new[] { here, here + "/textures", here + "/" + Path.GetFileNameWithoutExtension(path) + ".fbm" })
                if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d))
                {
                    if (!PicExt.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                    string n = Path.GetFileNameWithoutExtension(f), l = Safe(n).ToLowerInvariant(), joined = l.Replace("_", "").Replace("-", ""); var ws = Words(n.Replace('_', ' '));
                    var role = Roles.FirstOrDefault(r => r.words.Any(w => ws.Contains(w) || (w.Length > 6 && joined.Contains(w)))).role; if (role != null) found.Add((f.Replace('\\', '/'), role, l.Contains(me) ? 2 : l.Contains(self) ? 1 : 0));
                }
            Pic G(string role)
            {
                var c = found.Where(x => x.role == role).OrderByDescending(x => x.like).ThenBy(x => x.f.Length).ToArray(); if (c.Length == 0 || (c[0].like == 0 && c.Length > 1)) return null;      // (several, and none says it is this one's)
                L($"  {role} sheet found beside it: {Path.GetFileName(c[0].f)}"); return ReadFile(c[0].f);
            }
            s.baseMap ??= G("base"); s.normal ??= G("normal"); s.mr ??= G("mr"); if (s.mr == null) { s.metal ??= G("metal"); s.rough ??= G("rough"); if (s.rough == null) s.gloss ??= G("gloss"); }
            if (s.mr != null || s.metal != null) s.met = -1f; s.occ ??= G("occ");
            if (s.emis == null && (s.emis = G("emis")) != null && s.emit.maxColorComponent < 0.01f) s.emit = Color.white;
        }
        static Pic Read(Texture2D t, bool linear)
        {
            var p = AssetDatabase.GetAssetPath(t); return PicExt.Contains(Path.GetExtension(p).ToLowerInvariant()) ? ReadFile(p) ?? Grab(t, linear) : Grab(t, linear);
        }
        static Pic Grab(Texture2D t, bool linear)
        {
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB); var keep = RenderTexture.active; Graphics.Blit(t, rt); RenderTexture.active = rt;
            var o = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, linear); o.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); RenderTexture.active = keep; RenderTexture.ReleaseTemporary(rt);
            var r = new Pic { w = t.width, h = t.height, px = o.GetPixels32() }; Object.DestroyImmediate(o); return r;
        }
        static Pic ReadFile(string p)
        {
            string e = Path.GetExtension(p).ToLowerInvariant(); if (e == ".png" || e == ".jpg" || e == ".jpeg") return Decode(File.ReadAllBytes(p));
            // (the other formats through Unity's own import, as plain pixels for a moment, then as it was)
            if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) return null;
            var was = (ti.textureType, ti.sRGBTexture, ti.textureCompression, ti.maxTextureSize, ti.npotScale);
            ti.textureType = TextureImporterType.Default; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.maxTextureSize = 8192; ti.npotScale = TextureImporterNPOTScale.None; ti.SaveAndReimport();
            var r = Grab(AssetDatabase.LoadAssetAtPath<Texture2D>(p), !ti.sRGBTexture);
            (ti.textureType, ti.sRGBTexture, ti.textureCompression, ti.maxTextureSize, ti.npotScale) = was; ti.SaveAndReimport(); return r;
        }
    }
    static Pic Decode(byte[] b)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); if (!t.LoadImage(b)) { Object.DestroyImmediate(t); return null; }
        var r = new Pic { w = t.width, h = t.height, px = t.GetPixels32() }; Object.DestroyImmediate(t); return r;
    }

    // ---------------------------------------------------------------------------------------- pixels
    static int Wide(Pic p) => p == null ? 0 : Mathf.Max(p.w, p.h);
    static byte B8(float v) => (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));
    static float[] Lum(float[] r, float[] g, float[] b) { var o = new float[r.Length]; Parallel.For(0, o.Length, i => o[i] = 0.2126f * r[i] + 0.7152f * g[i] + 0.0722f * b[i]); return o; }
    // to the sheet's size: smaller by the mean of what each pixel covers, larger by a Catmull-Rom curve (sharper than a straight line)
    static float[][] Fit(Pic p, int S)
    {
        var o = new[] { new float[S * S], new float[S * S], new float[S * S], new float[S * S] }; float fx = (float)p.w / S, fy = (float)p.h / S; var px = p.px; int w = p.w, h = p.h;
        if (w == S && h == S) { Parallel.For(0, S * S, i => { var c = px[i]; o[0][i] = c.r / 255f; o[1][i] = c.g / 255f; o[2][i] = c.b / 255f; o[3][i] = c.a / 255f; }); return o; }
        Parallel.For(0, S, y =>
        {
            for (int x = 0; x < S; x++)
            {
                Vector4 sum = default; float ws = 0f;
                if (fx > 1.01f || fy > 1.01f)
                {
                    int x0 = (int)(x * fx), x1 = Mathf.Max(x0 + 1, (int)((x + 1) * fx)), y0 = (int)(y * fy), y1 = Mathf.Max(y0 + 1, (int)((y + 1) * fy));
                    for (int j = y0; j < y1; j++) for (int i = x0; i < x1; i++) { var c = px[Mathf.Min(j, h - 1) * w + Mathf.Min(i, w - 1)]; sum += new Vector4(c.r, c.g, c.b, c.a); ws++; }
                }
                else
                {
                    float u = (x + 0.5f) * fx - 0.5f, v = (y + 0.5f) * fy - 0.5f; int iu = Mathf.FloorToInt(u), iv = Mathf.FloorToInt(v);
                    for (int j = -1; j < 3; j++) { float wy = Curve(v - iv - j); int row = ((iv + j) % h + h) % h * w; for (int i = -1; i < 3; i++) { float q = wy * Curve(u - iu - i); var c = px[row + ((iu + i) % w + w) % w]; sum += new Vector4(c.r, c.g, c.b, c.a) * q; ws += q; } }
                }
                sum /= ws * 255f; int at = y * S + x; o[0][at] = Mathf.Clamp01(sum.x); o[1][at] = Mathf.Clamp01(sum.y); o[2][at] = Mathf.Clamp01(sum.z); o[3][at] = Mathf.Clamp01(sum.w);
            }
        });
        return o;
    }
    static float Curve(float t) { t = Mathf.Abs(t); return t < 1f ? 1.5f * t * t * t - 2.5f * t * t + 1f : t < 2f ? -0.5f * t * t * t + 2.5f * t * t - 4f * t + 2f : 0f; }
    // two box passes each way: near a Gaussian, at the same cost for any width; the sheet taken as repeating
    static float[] Blur(float[] a, int S, int r)
    {
        var src = a; float q = 1f / (2 * r + 1);
        for (int pass = 0; pass < 2; pass++)
        {
            var i0 = src; var b = new float[a.Length]; var c = new float[a.Length];
            Parallel.For(0, S, y => { int o = y * S; float s = 0f; for (int i = -r; i <= r; i++) s += i0[o + (i + S) % S]; for (int x = 0; x < S; x++) { b[o + x] = s * q; s += i0[o + (x + r + 1) % S] - i0[o + (x - r + S) % S]; } });
            Parallel.For(0, S, x => { float s = 0f; for (int i = -r; i <= r; i++) s += b[(i + S) % S * S + x]; for (int y = 0; y < S; y++) { c[y * S + x] = s * q; s += b[(y + r + 1) % S * S + x] - b[(y - r + S) % S * S + x]; } });
            src = c;
        }
        return src;
    }
    // the normals' grain (a generator's wobble) taken out where there is no edge; gives the grain it measured
    static float Polish(float[] nx, float[] ny, int S)
    {
        int r = Mathf.Max(1, S / 1024); var bx = Blur(nx, S, r); var by = Blur(ny, S, r); double sum = 0; int n = 0;
        for (int i = 0; i < nx.Length; i += 29) { float d = Mathf.Abs(nx[i] - bx[i]) + Mathf.Abs(ny[i] - by[i]); if (d < 0.12f) { sum += d; n++; } }
        float grain = n > 0 ? (float)(sum / n) : 0f, edge = Mathf.Max(0.08f, grain * 3f); if (grain <= 0.02f) return grain;
        Parallel.For(0, nx.Length, i => { float t = Mathf.Clamp01((Mathf.Abs(nx[i] - bx[i]) + Mathf.Abs(ny[i] - by[i])) / edge), q = 0.7f * (1f - t * t * (3f - 2f * t)); nx[i] += (bx[i] - nx[i]) * q; ny[i] += (by[i] - ny[i]) * q; });
        return grain;
    }
    static float[] Noise(int S)
    {
        var o = new float[S * S]; Parallel.For(0, S, y => { for (int x = 0; x < S; x++) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; o[y * S + x] = ((h ^ (h >> 16)) & 0xffff) / 32768f - 1f; } });
        return Blur(o, S, 1);
    }
    static float Mean(float[] a, bool[] mask, bool size) { double s = 0; int n = 0; for (int i = 0; i < a.Length; i += 17) if (mask == null || mask[i]) { s += size ? Math.Abs(a[i]) : a[i]; n++; } return n > 0 ? (float)(s / n) : 1f; }
    static float Percentile(float[] a, bool[] mask, float p)
    {
        var h = new int[1024]; int n = 0, c = 0; for (int i = 0; i < a.Length; i += 3) if (mask == null || mask[i]) { h[Mathf.Clamp((int)(a[i] * 1023f), 0, 1023)]++; n++; }
        for (int i = 0; i < 1024; i++) { c += h[i]; if (c > n * p) return i / 1023f; } return 1f;
    }
    static void Stats(float[] l, float[] r, float[] g, float[] b, bool[] mask, out float p1, out float p50, out float p99, out float sat, out float sd)
    {
        p1 = Percentile(l, mask, 0.01f); p50 = Percentile(l, mask, 0.5f); p99 = Percentile(l, mask, 0.99f); double s = 0, m = 0, q = 0; int n = 0;
        for (int i = 0; i < l.Length; i += 7) { if (mask != null && !mask[i]) continue; float hi = Mathf.Max(r[i], Mathf.Max(g[i], b[i])), lo = Mathf.Min(r[i], Mathf.Min(g[i], b[i])); s += hi > 1e-3f ? (hi - lo) / hi : 0f; m += l[i]; q += l[i] * l[i]; n++; }
        n = Math.Max(n, 1); sat = (float)(s / n); sd = (float)Math.Sqrt(Math.Max(0, q / n - m / n * (m / n)));
    }

    // ---------------------------------------------------------------------------------------- the faces of one material on its sheet
    class Cover
    {
        class Part { public Vector2[] uv; public Vector3[] p, n; public int[] t; }
        struct Hit { public int part, tri; public float b, c; }
        readonly List<Part> parts = new List<Part>();
        public readonly bool Baked; public readonly string Says; public readonly float UvPerUnit;
        public Cover(List<(Renderer r, int sub)> use)
        {
            double au = 0, aw = 0; bool outside = false; string miss = "";
            foreach (var (r, sub) in use)
            {
                // where it stands: a skinned man as his renderer draws him, in the pose he came in
                Mesh m; bool mine = r is SkinnedMeshRenderer; if (mine) { m = new Mesh(); ((SkinnedMeshRenderer)r).BakeMesh(m, true); } else m = r.GetComponent<MeshFilter>().sharedMesh;
                var q = new Part { uv = m.uv, p = m.vertices, n = m.normals, t = m.GetTriangles(sub) }; if (mine) Object.DestroyImmediate(m);
                if (q.uv.Length != q.p.Length) { miss = ", a part without coordinates"; continue; }
                var mx = r.transform.localToWorldMatrix; var nm = mx.inverse.transpose; for (int i = 0; i < q.p.Length; i++) { q.p[i] = mx.MultiplyPoint3x4(q.p[i]); q.n[i] = nm.MultiplyVector(q.n[i]).normalized; }
                parts.Add(q);
                for (int i = 0; i < q.t.Length; i += 3)
                {
                    Vector2 a = q.uv[q.t[i]], b = q.uv[q.t[i + 1]], c = q.uv[q.t[i + 2]]; au += Math.Abs((b.x - a.x) * (double)(c.y - a.y) - (b.y - a.y) * (double)(c.x - a.x)) * 0.5; aw += Vector3.Cross(q.p[q.t[i + 1]] - q.p[q.t[i]], q.p[q.t[i + 2]] - q.p[q.t[i]]).magnitude * 0.5;
                    if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) < -0.01f || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) > 1.01f || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < -0.01f || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > 1.01f) outside = true;
                }
            }
            UvPerUnit = aw > 0 ? (float)Math.Sqrt(au / aw) : 0f;
            if (parts.Count == 0 || au <= 0) { Says = "no sheet coordinates"; return; }
            if (outside) { Says = "its sheet repeats over it" + miss; return; }
            // does one place on the sheet dress two places on the model (mirrored halves)?
            int hit = 0, twice = 0; const int D = 512; Raster(D, prev => { if (prev >= 0) twice++; else hit++; }); float over = hit > 0 ? (float)twice / hit : 1f;
            Baked = over < 0.6f; Says = $"covers {100f * hit / (D * D):F0} % of its sheet, {100f * over:F0} % of that twice{miss}";
        }
        Hit[] Raster(int D, Action<int> seen)
        {
            var h = new Hit[D * D]; for (int i = 0; i < h.Length; i++) h[i].part = -1;
            for (int k = 0; k < parts.Count; k++)
            {
                var uv = parts[k].uv; var t = parts[k].t;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector2 a = uv[t[i]] * D, b = uv[t[i + 1]] * D, c = uv[t[i + 2]] * D; float den = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); if (Mathf.Abs(den) < 1e-9f) continue;
                    int x0 = Mathf.Max(0, (int)Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = Mathf.Min(D - 1, (int)Mathf.Max(a.x, Mathf.Max(b.x, c.x))), y0 = Mathf.Max(0, (int)Mathf.Min(a.y, Mathf.Min(b.y, c.y))), y1 = Mathf.Min(D - 1, (int)Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f - a.x, py = y + 0.5f - a.y, wb = (px * (c.y - a.y) - py * (c.x - a.x)) / den, wc = ((b.x - a.x) * py - (b.y - a.y) * px) / den; if (wb < 0f || wc < 0f || wb + wc > 1f) continue;
                        int q = y * D + x; seen?.Invoke(h[q].part); h[q] = new Hit { part = k, tri = i, b = wb, c = wc };
                    }
                }
            }
            return h;
        }
        public bool[] Mask(int S) { int D = Mathf.Min(S, 1024), f = S / D; var h = Raster(D, null); var m = new bool[S * S]; Parallel.For(0, S, y => { for (int x = 0; x < S; x++) m[y * S + x] = h[y / f * D + x / f].part >= 0; }); return m; }

        // how much of the sky over each point its own shape leaves open: 48 rays over the half sphere, weighted by the cosine, near hits more
        public float[] Shade(Rays rays, int D, float reach, int S)
        {
            var h = Raster(D, null); var at = new List<int>(); var open = new float[D * D]; for (int i = 0; i < h.Length; i++) { open[i] = -1f; if (h[i].part >= 0) at.Add(i); } if (at.Count == 0) return null;
            const int R = 48, Batch = 16384; float eps = Mathf.Max(reach * 0.01f, rays.Size * 2e-4f); var qp = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, true);
            var dirs = new Vector3[R]; for (int i = 0; i < R; i++) { float u = (i + 0.5f) / R, ph = i * 2.39996323f, r = Mathf.Sqrt(u); dirs[i] = new Vector3(r * Mathf.Cos(ph), r * Mathf.Sin(ph), Mathf.Sqrt(1f - u)); }
            for (int from = 0; from < at.Count; from += Batch)
            {
                int n = Mathf.Min(Batch, at.Count - from); using var cmd = new NativeArray<RaycastCommand>(n * R, Allocator.TempJob); using var res = new NativeArray<RaycastHit>(n * R, Allocator.TempJob); var cw = cmd;
                for (int i = 0; i < n; i++)
                {
                    var q = h[at[from + i]]; var pt = parts[q.part]; var t = pt.t; float wa = 1f - q.b - q.c; var pos = pt.p[t[q.tri]] * wa + pt.p[t[q.tri + 1]] * q.b + pt.p[t[q.tri + 2]] * q.c; var nn = (pt.n[t[q.tri]] * wa + pt.n[t[q.tri + 1]] * q.b + pt.n[t[q.tri + 2]] * q.c).normalized; if (nn == Vector3.zero) nn = Vector3.up;
                    var tx = Vector3.Cross(Mathf.Abs(nn.y) < 0.9f ? Vector3.up : Vector3.right, nn).normalized; var ty = Vector3.Cross(nn, tx); float rot = at[from + i] * 0.7548777f % 1f * 6.2831853f, cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
                    for (int j = 0; j < R; j++) { var d = dirs[j]; cw[i * R + j] = new RaycastCommand(rays.Scene, pos + nn * eps, tx * (d.x * cs - d.y * sn) + ty * (d.x * sn + d.y * cs) + nn * d.z, qp, reach); }
                }
                RaycastCommand.ScheduleBatch(cmd, res, 256, 1).Complete();
                for (int i = 0; i < n; i++) { float s = 0f; for (int j = 0; j < R; j++) { var r = res[i * R + j]; if (r.colliderEntityId != default) { float d = r.distance / reach; s += 1f - d * d; } } open[at[from + i]] = 1f - s / R; }
            }
            // past the edge of each island, so the mip levels do not draw the empty sheet in
            for (int pass = 0; pass < 12; pass++)
            {
                var was = (float[])open.Clone();
                Parallel.For(0, D, y => { for (int x = 0; x < D; x++) { int i = y * D + x; if (was[i] >= 0f) continue; float s = 0f; int c = 0; for (int yy = Mathf.Max(0, y - 1); yy <= Mathf.Min(D - 1, y + 1); yy++) for (int xx = Mathf.Max(0, x - 1); xx <= Mathf.Min(D - 1, x + 1); xx++) { float v = was[yy * D + xx]; if (v >= 0f) { s += v; c++; } } if (c > 0) open[i] = s / c; } });
            }
            for (int i = 0; i < open.Length; i++) if (open[i] < 0f) open[i] = 1f;
            var f = Blur(open, D, 1); if (D == S) return f; var o = new float[S * S]; float k = (float)D / S;
            Parallel.For(0, S, y => { for (int x = 0; x < S; x++) { float u = Mathf.Clamp((x + 0.5f) * k - 0.5f, 0, D - 1.001f), v = Mathf.Clamp((y + 0.5f) * k - 0.5f, 0, D - 1.001f); int a = (int)u, b = (int)v; float fu = u - a, fv = v - b; o[y * S + x] = Mathf.Lerp(Mathf.Lerp(f[b * D + a], f[b * D + a + 1], fu), Mathf.Lerp(f[(b + 1) * D + a], f[(b + 1) * D + a + 1], fu), fv); } });
            return o;
        }
    }

    // the model alone in a world of its own for the rays: nothing of the open scene is hit
    class Rays : IDisposable
    {
        public readonly PhysicsScene Scene; public readonly float Size; readonly UnityEngine.SceneManagement.Scene world; readonly List<Mesh> tmp = new List<Mesh>();
        public Rays(Renderer[] rs, float size)
        {
            Size = size; world = EditorSceneManager.NewPreviewScene(); Scene = PhysicsSceneExtensions.GetPhysicsScene(world);
            foreach (var r in rs)
            {
                var g = new GameObject("shape"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, world); Mesh m;
                if (r is SkinnedMeshRenderer s) { m = new Mesh(); s.BakeMesh(m, true); tmp.Add(m); } else m = r.GetComponent<MeshFilter>().sharedMesh;
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale; g.AddComponent<MeshCollider>().sharedMesh = m;
            }
            Physics.SyncTransforms();
        }
        public void Dispose() { EditorSceneManager.ClosePreviewScene(world); foreach (var m in tmp) Object.DestroyImmediate(m); }
    }

    // ---------------------------------------------------------------------------------------- a glTF file's own pictures, byte for byte
    static class Gltf
    {
#pragma warning disable 0649
        [Serializable] class Doc { public Mat[] materials; public Tex[] textures; public Img[] images; public View[] bufferViews; public Buf[] buffers; }
        [Serializable] class Mat { public string name; public Pbr pbrMetallicRoughness; public Ref normalTexture, occlusionTexture, emissiveTexture; public float[] emissiveFactor; public string alphaMode; public float alphaCutoff = 0.5f; }
        [Serializable] class Pbr { public float[] baseColorFactor; public Ref baseColorTexture, metallicRoughnessTexture; public float metallicFactor = 1f, roughnessFactor = 1f; }
        [Serializable] class Ref { public int index = -1; }
        [Serializable] class Tex { public int source = -1; }
        [Serializable] class Img { public string uri; public int bufferView = -1; }
        [Serializable] class View { public int buffer, byteOffset, byteLength; }
        [Serializable] class Buf { public string uri; }
#pragma warning restore 0649
        public static Dictionary<string, Src> Read(string path, Action<string> log)
        {
            var b = File.ReadAllBytes(path); string json; byte[] bin = null;
            if (b.Length > 20 && b[0] == 'g' && b[1] == 'l' && b[2] == 'T' && b[3] == 'F')
            {
                int n = BitConverter.ToInt32(b, 12), at = 20 + n; json = Encoding.UTF8.GetString(b, 20, n);
                if (at + 8 <= b.Length) { bin = new byte[Math.Min(BitConverter.ToInt32(b, at), b.Length - at - 8)]; Array.Copy(b, at + 8, bin, 0, bin.Length); }
            }
            else json = Encoding.UTF8.GetString(b);
            var d = JsonUtility.FromJson<Doc>(json); var o = new Dictionary<string, Src>(); if (d.materials == null) return o; string here = Path.GetDirectoryName(path); var pics = new Dictionary<int, Pic>();
            byte[] From(string u) => u.StartsWith("data:") ? Convert.FromBase64String(u.Substring(u.IndexOf(',') + 1)) : File.ReadAllBytes(Path.Combine(here, Uri.UnescapeDataString(u)));
            Pic P(Ref r)
            {
                if (r == null || r.index < 0 || d.textures == null || r.index >= d.textures.Length) return null;
                int s = d.textures[r.index].source; if (s < 0 || d.images == null || s >= d.images.Length) { log("  (a picture in a format that cannot be read here: left out)"); return null; }
                if (pics.TryGetValue(s, out var p)) return p; var im = d.images[s]; byte[] q;
                if (!string.IsNullOrEmpty(im.uri)) q = From(im.uri); else { var v = d.bufferViews[im.bufferView]; var src = bin != null && v.buffer == 0 ? bin : From(d.buffers[v.buffer].uri); q = new byte[v.byteLength]; Array.Copy(src, v.byteOffset, q, 0, v.byteLength); }
                return pics[s] = Decode(q);
            }
            for (int i = 0; i < d.materials.Length; i++)
            {
                var m = d.materials[i]; var pb = m.pbrMetallicRoughness ?? new Pbr(); var c = pb.baseColorFactor; var e = m.emissiveFactor; var s = new Src { name = string.IsNullOrEmpty(m.name) ? "material_" + i : m.name };
                s.baseMap = P(pb.baseColorTexture); s.mr = P(pb.metallicRoughnessTexture); s.normal = P(m.normalTexture); s.occ = P(m.occlusionTexture); s.emis = P(m.emissiveTexture); if (c != null && c.Length == 4) s.col = new Color(c[0], c[1], c[2], c[3]);
                if (s.mr != null || pb.metallicFactor != 1f || pb.roughnessFactor != 1f) { s.met = pb.metallicFactor; s.smooth = 1f - pb.roughnessFactor; }      // (else the format's defaults, full metal and full roughness: nothing was said)
                if (e != null && e.Length == 3) s.emit = new Color(e[0], e[1], e[2]);
                s.alpha = m.alphaMode == "BLEND" ? 2 : m.alphaMode == "MASK" ? 1 : 0; s.cut = m.alphaCutoff; o[s.name] = s;
            }
            return o;
        }
    }
}
