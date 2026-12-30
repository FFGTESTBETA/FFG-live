// FFG Live. Pixel coordinates refer to the unscaled capture surface.
// W, H, TILE, FAST and DETAIL are defined by the host at compile time.
cbuffer Controls : register(b0) {
    float phase;
    float gain;
    float split;
    float reserved;
};
Texture2D<float4> A : register(t0);
Texture2D<float4> B : register(t1);
Texture2D<float4> Field : register(t2);

float4 vertex(uint i : SV_VertexID) : SV_Position {
    return float4(i == 1 ? 3 : -1, i == 2 ? -3 : 1, 0, 1);
}

int2 bound(int2 p) { return clamp(p, 0, int2(W - 1, H - 1)); }
float3 aAt(int2 p) { return A.Load(int3(bound(p), 0)).rgb; }
float3 bAt(int2 p) { return B.Load(int3(bound(p), 0)).rgb; }
float delta(float3 a, float3 b) { return dot(abs(a - b), float3(.299, .587, .114)); }

// A symmetric matching cost. Clip outliers so a single bright pixel
// cannot steer the entire tile. Prefer small displacements on ties.
float errorAt(int2 p, int2 d) {
    int2 left = p - (d >> 1), right = left + d;
    float e = 0;
    [unroll] for (int i = -1; i <= 1; ++i) {
        [unroll] for (int j = -1; j <= 1; ++j) {
            int2 q = int2(i, j) * (TILE / 2 - 1);
            e += min(.32, delta(aAt(left + q), bAt(right + q)));
        }
    }
    return e / 9 + .0002 * (abs(d.x) + abs(d.y));
}

void consider(int2 p, int2 trial, inout float best, inout int2 motion) {
    float e = errorAt(p, trial);
    if (e < best) { best = e; motion = trial; }
}

float4 flow(float4 pos : SV_Position) : SV_Target {
    int2 p = int2(pos.xy) * TILE + TILE / 2;
    int2 d = 0;
    float still = errorAt(p, d), best = still;
    if (still < .002) return float4(0, 0, still, still);
    [loop] for (int stride = 16; stride > 0; stride /= 2) {
        int2 start = d;
        [loop] for (int i = -1; i <= 1; ++i) {
            [loop] for (int j = -1; j <= 1; ++j) {
                if (i || j) consider(p, start + int2(i, j) * stride, best, d);
            }
        }
    }
    // Slow or nearly horizontal motion often gets lost at coarse strides.
#if !FAST
    [loop] for (int x = -4; x <= 4; x += 2)
        [loop] for (int y = -4; y <= 4; y += 2)
            consider(p, int2(x, y), best, d);
#endif
    if (best > .001) {
        [loop] for (int h = -40; h <= 40; h += FAST ? 4 : 2)
            consider(p, int2(h, 0), best, d);
#if DETAIL
        [loop] for (int v = -32; v <= 32; v += 2)
            consider(p, int2(0, v), best, d);
#endif
    }
    int2 center = d;
    [loop] for (int u = -1; u <= 1; ++u)
        [loop] for (int v2 = -1; v2 <= 1; ++v2)
            consider(p, center + int2(u, v2), best, d);
    return float4(d, best, still);
}

// Subpixel reconstruction is only paid for the best candidate in Detail.
float3 pairAt(int2 q, int2 d) { return lerp(aAt(q), bAt(q + d), phase); }
float3 subpixel(int2 p, int2 d) {
    float2 q = float2(p) - phase * d;
    int2 s = int2(floor(q));
    float2 f = frac(q);
    float3 lo = lerp(pairAt(s,d), pairAt(s+int2(1,0),d), f.x);
    float3 hi = lerp(pairAt(s+int2(0,1),d), pairAt(s+1,d), f.x);
    return lerp(lo, hi, f.y);
}

float3 intermediate(int2 p, float3 a) {
    float3 b = bAt(p);
    float3 fallback = phase <= .5 ? a : b;
    float change = delta(a,b);
    int2 right = p + int2(1,0), down = p + int2(0,1);
    // Keep stationary HUD edges and skip matching in unchanged areas.
    if (change < .001 && (delta(a,aAt(right)) > .09 || delta(a,aAt(down)) > .09)) return a;
    if (change < .003 && delta(aAt(right),bAt(right)) < .005 &&
        delta(aAt(down),bAt(down)) < .005) return a;

    float2 grid = (float2(p) - TILE / 2) / TILE;
    float2 local = frac(grid);
    int2 origin = int2(floor(grid));
    float score = 1;
    float3 result = fallback;
    int2 winner = 0;
    [unroll] for (int i = 0; i < 2; ++i) {
        [unroll] for (int j = 0; j < 2; ++j) {
            int2 cell = clamp(origin + int2(i,j), 0, int2((W-1)/TILE, (H-1)/TILE));
            float4 match = Field.Load(int3(cell,0));
            int2 motion = int2(match.xy);
            int2 l = p - int2(round(match.xy * phase)), r = l + motion;
            float3 ca = aAt(l), cb = bAt(r);
            float cost = delta(ca,cb) + .38 * match.z + .012 * distance(local,float2(i,j));
#if !FAST
            float context = min(delta(aAt(l+int2(2,0)),bAt(r+int2(2,0))),
                                delta(aAt(l-int2(0,2)),bAt(r-int2(0,2))));
            cost += .09 * min(.4, context);
#endif
            if (all(l == bound(l)) && all(r == bound(r)) && cost < score && any(motion != 0)) {
                score = cost;
                result = lerp(ca,cb,phase);
                winner = motion;
            }
        }
    }
    // At disocclusions or cuts, stop warping instead of inventing detail.
#if DETAIL
    if (score < .135) result = subpixel(p,winner);
#endif
    return lerp(fallback, result, 1 - smoothstep(.04, .135, score));
}

float4 outputFrame(float4 pos : SV_Position) : SV_Target {
    int2 p = int2(pos.xy);
    float3 a = aAt(p);
    if (split > .5 && pos.x < W * .5) return float4(a,1);
    [branch] if (phase <= 0) return float4(a * gain,1);
    return float4(intermediate(p,a) * gain,1);
}
