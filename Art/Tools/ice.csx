int N = 512;
var rng = new System.Random(41);
float[] lattice = new float[4096];
for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)rng.NextDouble();
float Hash(int x, int y, int s) => lattice[((x * 73856093) ^ (y * 19349663) ^ (s * 83492791)) & 4095];
float Value(float x, float y, int s)
{
    int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
    float fx = x - x0, fy = y - y0;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
    float a = Mathf.Lerp(Hash(x0, y0, s), Hash(x0 + 1, y0, s), fx);
    float b = Mathf.Lerp(Hash(x0, y0 + 1, s), Hash(x0 + 1, y0 + 1, s), fx);
    return Mathf.Lerp(a, b, fy);
}
float Fbm(float x, float y, int s, int octaves)
{
    float total = 0, amp = 1, norm = 0, f = 1;
    for (int o = 0; o < octaves; o++) { total += Value(x * f, y * f, s + o * 7) * amp; norm += amp; amp *= 0.5f; f *= 2.03f; }
    return total / norm;
}
var seeds = new List<Vector2>();
for (int i = 0; i < 70; i++)
{
    float rr = Mathf.Pow((float)rng.NextDouble(), 0.75f) * 0.95f;
    float aa = (float)rng.NextDouble() * Mathf.PI * 2;
    seeds.Add(new Vector2(Mathf.Cos(aa), Mathf.Sin(aa)) * rr);
}
var rays = new List<(float Angle, float Wobble, float Reach)>();
for (int i = 0; i < 11; i++) rays.Add((i / 11f * Mathf.PI * 2 + (float)rng.NextDouble() * 0.4f, (float)rng.NextDouble() * 10f, 0.55f + (float)rng.NextDouble() * 0.4f));
var pixels = new Color[N * N];
for (int py = 0; py < N; py++)
for (int px = 0; px < N; px++)
{
    float x = (px + 0.5f) / N * 2 - 1, y = (py + 0.5f) / N * 2 - 1;
    float r = Mathf.Sqrt(x * x + y * y);
    float ang = Mathf.Atan2(y, x);
    float edgeNoise = Fbm(Mathf.Cos(ang) * 2.2f + 5, Mathf.Sin(ang) * 2.2f + 5, 3, 5);
    float rim = 0.58f + 0.32f * edgeNoise;
    float fingers = Fbm(x * 9 + 2, y * 9 + 7, 11, 4);
    float outline = Mathf.Clamp01((rim - r) / 0.04f);
    float spill = Mathf.Clamp01((fingers - 0.55f) * 6f) * Mathf.Clamp01((rim + 0.22f - r) / 0.2f) * (r < rim + 0.22f ? 1 : 0);
    float cover = Mathf.Max(outline, spill * 0.8f);
    if (cover <= 0.001f) { pixels[py * N + px] = new Color(1, 1, 1, 0); continue; }
    float d1 = 9, d2 = 9;
    foreach (var s in seeds) { float d = (new Vector2(x, y) - s).sqrMagnitude; if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d; }
    float gap = Mathf.Sqrt(d2) - Mathf.Sqrt(d1);
    float crack = Mathf.Clamp01(1 - gap / 0.012f);
    float plateShade = Mathf.Clamp01(gap / 0.12f);
    float rayLine = 0;
    foreach (var ray in rays)
    {
        if (r > ray.Reach * rim / 0.75f) continue;
        if (r < 0.1f) continue;
        float bend = ray.Angle + 0.22f * (Value(r * 9f + ray.Wobble, ray.Wobble, 17) - 0.5f) + 0.06f * (Value(r * 40f, ray.Wobble * 3, 19) - 0.5f);
        float delta = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, bend * Mathf.Rad2Deg) * Mathf.Deg2Rad * r;
        float width = Mathf.Lerp(0.012f, 0.003f, r / ray.Reach);
        rayLine = Mathf.Max(rayLine, Mathf.Clamp01(1 - Mathf.Abs(delta) / width));
    }
    float frost = Fbm(x * 14, y * 14, 21, 5);
    float grain = Fbm(x * 60, y * 60, 31, 2);
    float sparkle = Mathf.Clamp01((Hash(px, py, 5) - 0.985f) * 70f) * Mathf.Clamp01(frost * 1.6f - 0.3f);
    float crater = Mathf.Clamp01(1 - r / 0.16f);
    float rimFrost = Mathf.Clamp01(1 - Mathf.Abs(r - rim) / 0.08f) * outline;
    Color deep = new Color(0.42f, 0.66f, 0.86f);
    Color pale = new Color(0.78f, 0.9f, 0.98f);
    Color snow = new Color(0.96f, 0.98f, 1f);
    Color c = Color.Lerp(deep, pale, 0.35f + 0.65f * plateShade * (0.6f + 0.4f * frost));
    c = Color.Lerp(c, snow, Mathf.Clamp01(frost * frost * 1.4f * (0.4f + 0.6f * grain)));
    c = Color.Lerp(c, snow, Mathf.Max(rimFrost * 0.8f, crater * 0.9f, spill * (1 - outline)));
    float lines = Mathf.Max(crack * 0.85f, rayLine);
    c = Color.Lerp(c, Color.white, lines);
    c += Color.white * sparkle * 0.6f;
    float a = 0.3f + 0.22f * frost + 0.25f * (1 - plateShade) + 0.25f * rimFrost + 0.35f * crater;
    a = Mathf.Max(a, lines * 0.95f);
    a = Mathf.Clamp01(a) * cover;
    a *= Mathf.Lerp(1f, 0.75f, Mathf.Clamp01(r / rim));
    pixels[py * N + px] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), a);
}
var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
tex.SetPixels(pixels);
tex.Apply();
System.IO.File.WriteAllBytes(@"D:\AssetsForMod\Crusher\Art\Fx\ice.png", ImageConversion.EncodeToPNG(tex));
UnityEngine.Object.Destroy(tex);
return "ok";
