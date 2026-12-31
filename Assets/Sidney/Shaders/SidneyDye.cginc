// The colours a player gives a piece of furniture (SH-099, SidDye): a piece has up to two colours of its own (its main one and
// a second), known by their tint and brightness; whatever is that colour takes the chosen one and keeps its light and shade.
// _DyeFrom = the piece's own colour (gamma), _DyeTo = the chosen one (gamma), alpha 1 = on.
#ifndef SIDNEY_DYE
#define SIDNEY_DYE
half4 _DyeFrom1, _DyeTo1, _DyeFrom2, _DyeTo2;
half DyeOff(half3 c, half3 from)
{
    half3 a = c / max(c.r + c.g + c.b, 0.12) - 0.3333, b = from / max(from.r + from.g + from.b, 0.12) - 0.3333, d = a - b;
    half r = dot(d, b / max(length(b), 0.05));                      // (stronger or paler of the same tint counts for less: that is light)
    half l = dot(c, half3(0.3, 0.59, 0.11)) - dot(from, half3(0.3, 0.59, 0.11));
    return sqrt(max(dot(d, d) - 0.64 * r * r, 0)) + max(0, abs(l) - 0.22) * 0.35;
}
half3 DyeOne(half3 c, half3 from, half3 to)
{
    half k = dot(c, half3(0.3, 0.59, 0.11)) / max(dot(from, half3(0.3, 0.59, 0.11)), 0.05);
    return saturate(to * clamp(k, 0.3, 1.3));
}
// c: linear albedo
half3 SidneyDye(half3 c)
{
    if (_DyeTo1.a + _DyeTo2.a < 0.5) return c;
    half3 g = pow(max(c, 0), 0.4545);
    half d1 = _DyeFrom1.a > 0.5 ? DyeOff(g, _DyeFrom1.rgb) : 9, d2 = _DyeFrom2.a > 0.5 ? DyeOff(g, _DyeFrom2.rgb) : 9;
    half m1 = _DyeTo1.a * smoothstep(0.105, 0.06, d1) * smoothstep(-0.012, 0.012, d2 - d1);
    half m2 = _DyeTo2.a * smoothstep(0.105, 0.06, d2) * smoothstep(-0.012, 0.012, d1 - d2);
    g = lerp(lerp(g, DyeOne(g, _DyeFrom1.rgb, _DyeTo1.rgb), m1), DyeOne(g, _DyeFrom2.rgb, _DyeTo2.rgb), m2);
    return pow(g, 2.2);
}
#endif
