// Easy Plug Socket (EPS) - プラグの変形
// SPDX-License-Identifier: MIT
//
// 使い方：頂点シェーダーの最初で EPS_DeformVertex(オブジェクト空間の位置, 法線, 接線) を呼ぶ。
// このファイルは Unity の組み込みインクルードに頼らない（どのシェーダーにも差し込めるようにするため）。
//
// ソケットの位置と向きは、VRChat SDK 3.10.6 以降の Material Contacts が
// レンダラーごとに書き込む配列から読む（Contact Receiver の「Write to Shaders」）。
//   _VRChatContact_Transforms_<名前>[0..7] : 近い順の Sender の形のワールド行列
//   _VRChatContact_Transforms_<名前>[8]    : Receiver の rootTransform（＝プラグの根元）のワールド行列
//   _VRChatContact_Data_<名前>[i].y        : 一致したタグのビット列（[8].y は個数）
#ifndef EPS_DEFORM_INCLUDED
#define EPS_DEFORM_INCLUDED

#define EPS_CONTACT_MAX 8
#define EPS_CONTACT_SELF 8
#define EPS_CURVE_SEGMENTS 8

// 受け手は 3 つ：
//   EPS_A … SPS・旧方式のソケット（点の Sender）を拾う、プラグに沿ったカプセル
//   EPS_O … ほかの人の EPS ソケット（球の Sender）を拾う、細いカプセル
//   EPS_S … 自分の EPS ソケットを拾う、細いカプセル
// EPS のソケットは A と O の両方に現れる。VRChat の Contact は混み合うと取りこぼすことがあるので、
// 片方が欠けても動くように二重にしてある。
uniform float4x4 _VRChatContact_Transforms_EPS_A[9];
uniform float4 _VRChatContact_Data_EPS_A[9];
uniform float4x4 _VRChatContact_Transforms_EPS_O[9];
uniform float4 _VRChatContact_Data_EPS_O[9];
uniform float4x4 _VRChatContact_Transforms_EPS_S[9];
uniform float4 _VRChatContact_Data_EPS_S[9];

// ビルド時にマテリアルへ書き込む値
uniform float _EPS_Enabled;
uniform float _EPS_Length;   // 根元から先端まで（プラグのローカル単位）
uniform float _EPS_Radius;   // 太さ（プラグのローカル単位）
uniform float4 _EPS_O2P0;    // オブジェクト空間 → プラグ空間（行 0〜2）
uniform float4 _EPS_O2P1;
uniform float4 _EPS_O2P2;
uniform float4 _EPS_P2O0;    // プラグ空間 → オブジェクト空間（行 0〜2）
uniform float4 _EPS_P2O1;
uniform float4 _EPS_P2O2;
// 1 のとき、O2P の結果はプラグのローカル単位（MeshRenderer）。0 のとき、すでにワールド単位（SkinnedMeshRenderer）。
uniform float _EPS_LocalScaled;

// ソケットの種類
#define EPS_KIND_HOLE 0.0
#define EPS_KIND_RING 1.0
#define EPS_KIND_RING_ONEWAY 2.0

float3 eps_col(float4x4 m, int c)
{
    return float3(m[0][c], m[1][c], m[2][c]);
}

// 原点から始まる 3 次ベジェ（p0 = 0）
float3 eps_bezier(float3 p1, float3 p2, float3 p3, float t)
{
    float u = 1.0 - t;
    return 3.0 * u * u * t * p1 + 3.0 * u * t * t * p2 + t * t * t * p3;
}

float3 eps_bezier_tangent(float3 p1, float3 p2, float3 p3, float t)
{
    float u = 1.0 - t;
    return 3.0 * u * u * p1 + 6.0 * u * t * (p2 - p1) + 3.0 * t * t * (p3 - p2);
}

// +Z を単位ベクトル dir へ最短で回す回転を v に掛ける
float3 eps_rotate_from_z(float3 dir, float3 v)
{
    float3 w = float3(-dir.y, dir.x, 0.0);
    float3 wv = cross(w, v);
    return v + wv + cross(w, wv) / max(1.0 + dir.z, 0.02);
}

// 1 つの候補を調べて、いまの最良より良ければ入れ替える
void eps_consider(
    float4x4 socketWorld, float4 data, float isSpsTag,
    float3x3 worldToPlug, float3 plugWorldPos, float len,
    inout float bestDist, inout float bestWeight, inout float3 bestPos, inout float3 bestDirIn, inout float bestKind)
{
    float3 worldPos = eps_col(socketWorld, 3);
    float3 axX = eps_col(socketWorld, 0);
    float3 axZ = eps_col(socketWorld, 2);
    float lenX = length(axX);
    float lenZ = length(axZ);
    if (lenZ < 1e-6) return;

    float3 e = mul(worldToPlug, worldPos - plugWorldPos);
    float3 nOut = mul(worldToPlug, axZ / lenZ);
    float nLen = length(nOut);
    if (nLen < 1e-6) return;
    nOut /= nLen;

    float kind = EPS_KIND_HOLE;
    uint tags = asuint(data.y);
    if (isSpsTag > 0.5)
    {
        // SPS3 と同じ符号化：X の大きさ = グループ(0-6) | 経路番号(7-9) | フラグ(10-14)
        uint packed = (uint)(lenX + 0.5);
        uint group = packed & 127u;
        uint pathIndex = (packed >> 7) & 7u;
        if (group == 0u || pathIndex != 0u) return;
        bool twoWay = ((packed >> 13) & 1u) != 0u;
        bool collapse = ((packed >> 14) & 1u) != 0u;
        kind = collapse ? EPS_KIND_HOLE : (twoWay ? EPS_KIND_RING : EPS_KIND_RING_ONEWAY);
    }
    else
    {
        // 旧方式（SPS1/2・TPS）：タグで穴か輪かを見分ける
        bool ring = ((tags >> 2) & 1u) != 0u;
        kind = ring ? EPS_KIND_RING : EPS_KIND_HOLE;
    }

    float3 dirIn = -nOut;
    if (kind == EPS_KIND_RING && dirIn.z < 0.0) dirIn = nOut;

    float dist = length(e);

    // 届く距離：根元から入口までが長さの 1.05 倍以内なら完全に、1.45 倍より遠ければ動かない
    float reach = 1.0 - smoothstep(len * 1.05, len * 1.45, dist);
    // 向き：プラグが入口の奥向きとおおよそ同じ側を向いていること
    float facing = smoothstep(-0.3, 0.2, dirIn.z);
    // 入口がプラグの根元より大きく後ろにあるときは動かない
    float behind = smoothstep(-0.6 * len, -0.2 * len, e.z);
    float weight = reach * facing * behind;
    if (weight <= 0.0) return;

    // 候補どうしは、プラグの軸（根元〜先端の線分）からの近さで比べる
    float zc = clamp(e.z, 0.0, len);
    float axisDist = length(e - float3(0.0, 0.0, zc));
    if (axisDist < bestDist)
    {
        bestDist = axisDist;
        bestWeight = weight;
        bestPos = e;
        bestDirIn = dirIn;
        bestKind = kind;
    }
}

// オブジェクト空間の位置・法線・接線を、近くのソケットに合わせて曲げる
void EPS_DeformVertex(inout float3 positionOS, inout float3 normalOS, inout float3 tangentOS)
{
    if (_EPS_Enabled < 0.5) return;

    int countA = clamp(asint(_VRChatContact_Data_EPS_A[EPS_CONTACT_SELF].y), 0, EPS_CONTACT_MAX);
    int countO = clamp(asint(_VRChatContact_Data_EPS_O[EPS_CONTACT_SELF].y), 0, EPS_CONTACT_MAX);
    int countS = clamp(asint(_VRChatContact_Data_EPS_S[EPS_CONTACT_SELF].y), 0, EPS_CONTACT_MAX);
    if (countA + countO + countS <= 0) return;

    float4x4 selfWorld = _VRChatContact_Transforms_EPS_S[EPS_CONTACT_SELF];
    if (countA > 0) selfWorld = _VRChatContact_Transforms_EPS_A[EPS_CONTACT_SELF];
    else if (countO > 0) selfWorld = _VRChatContact_Transforms_EPS_O[EPS_CONTACT_SELF];

    // プラグの根元の向き（直交基底）と、いまの尺度。距離はすべてワールド単位で扱う。
    float3 selfX = eps_col(selfWorld, 0);
    float3 selfY = eps_col(selfWorld, 1);
    float3 selfZ = eps_col(selfWorld, 2);
    float plugScale = length(selfZ);
    if (plugScale < 1e-6) return;
    float3x3 worldToPlug = float3x3(
        selfX / max(length(selfX), 1e-6),
        selfY / max(length(selfY), 1e-6),
        selfZ / plugScale);
    float3 plugWorldPos = eps_col(selfWorld, 3);
    float plugLength = max(_EPS_Length * plugScale, 1e-5);
    float plugRadius = max(_EPS_Radius * plugScale, 1e-5);
    float unit = lerp(1.0, plugScale, saturate(_EPS_LocalScaled));

    float bestDist = 1e9;
    float bestWeight = 0.0;
    float3 bestPos = float3(0.0, 0.0, 0.0);
    float3 bestDirIn = float3(0.0, 0.0, 1.0);
    float bestKind = EPS_KIND_HOLE;

    int i;
    for (i = 0; i < EPS_CONTACT_MAX; i++)
    {
        if (i < countA)
        {
            float4 d = _VRChatContact_Data_EPS_A[i];
            // タグの並び：0 = SPS/Socket/_public、1 = SPSLL_Socket_Hole、2 = SPSLL_Socket_Ring、3 = TPS_Orf_Root
            float isSps = (asuint(d.y) & 1u) != 0u ? 1.0 : 0.0;
            eps_consider(_VRChatContact_Transforms_EPS_A[i], d, isSps, worldToPlug, plugWorldPos, plugLength,
                bestDist, bestWeight, bestPos, bestDirIn, bestKind);
        }
    }
    for (i = 0; i < EPS_CONTACT_MAX; i++)
    {
        if (i < countO)
        {
            // EPS のソケットは、いつも SPS3 と同じ符号化
            eps_consider(_VRChatContact_Transforms_EPS_O[i], _VRChatContact_Data_EPS_O[i], 1.0, worldToPlug, plugWorldPos, plugLength,
                bestDist, bestWeight, bestPos, bestDirIn, bestKind);
        }
    }
    for (i = 0; i < EPS_CONTACT_MAX; i++)
    {
        if (i < countS)
        {
            eps_consider(_VRChatContact_Transforms_EPS_S[i], _VRChatContact_Data_EPS_S[i], 1.0, worldToPlug, plugWorldPos, plugLength,
                bestDist, bestWeight, bestPos, bestDirIn, bestKind);
        }
    }
    if (bestWeight <= 0.0) return;

    // オブジェクト空間 → プラグ空間
    float4 pos4 = float4(positionOS, 1.0);
    float3 p = float3(dot(_EPS_O2P0, pos4), dot(_EPS_O2P1, pos4), dot(_EPS_O2P2, pos4)) * unit;
    float3 n = float3(dot(_EPS_O2P0.xyz, normalOS), dot(_EPS_O2P1.xyz, normalOS), dot(_EPS_O2P2.xyz, normalOS));
    float3 tg = float3(dot(_EPS_O2P0.xyz, tangentOS), dot(_EPS_O2P1.xyz, tangentOS), dot(_EPS_O2P2.xyz, tangentOS));

    float s = max(p.z, 0.0);
    float chord = length(bestPos);
    float handle = chord * 0.4;
    float3 c1 = float3(0.0, 0.0, handle);
    float3 c2 = bestPos - bestDirIn * handle;
    float3 c3 = bestPos;

    // ベジェの長さを区間ごとに足しながら、s に当たる位置を探す
    float3 prev = float3(0.0, 0.0, 0.0);
    float acc = 0.0;
    float tHit = 1.0;
    float found = 0.0;
    int j;
    for (j = 1; j <= EPS_CURVE_SEGMENTS; j++)
    {
        float tj = j / (float)EPS_CURVE_SEGMENTS;
        float3 cur = eps_bezier(c1, c2, c3, tj);
        float seg = length(cur - prev);
        if (found < 0.5 && s <= acc + seg)
        {
            tHit = ((j - 1) + (s - acc) / max(seg, 1e-6)) / (float)EPS_CURVE_SEGMENTS;
            found = 1.0;
        }
        acc += seg;
        prev = cur;
    }
    float entryLength = acc;

    float3 center;
    float3 dir;
    if (found > 0.5 && chord > 1e-5)
    {
        center = eps_bezier(c1, c2, c3, tHit);
        float3 tangent = eps_bezier_tangent(c1, c2, c3, tHit);
        float tl = length(tangent);
        dir = tl > 1e-6 ? tangent / tl : bestDirIn;
    }
    else
    {
        center = bestPos + bestDirIn * (s - entryLength);
        dir = bestDirIn;
    }

    // 穴のときは、入口より奥の部分を細くして見えなくする
    float radial = 1.0;
    if (bestKind == EPS_KIND_HOLE)
    {
        float inside = s - entryLength;
        radial = 1.0 - smoothstep(0.0, plugRadius * 2.0, inside);
    }

    float3 offset = float3(p.x * radial, p.y * radial, min(p.z, 0.0));
    float3 bent = center + eps_rotate_from_z(dir, offset);
    float3 bentN = eps_rotate_from_z(dir, n);
    float3 bentT = eps_rotate_from_z(dir, tg);

    p = lerp(p, bent, bestWeight);
    n = lerp(n, bentN, bestWeight);
    tg = lerp(tg, bentT, bestWeight);

    // プラグ空間 → オブジェクト空間
    float4 p4 = float4(p / unit, 1.0);
    positionOS = float3(dot(_EPS_P2O0, p4), dot(_EPS_P2O1, p4), dot(_EPS_P2O2, p4));
    float3 nOS = float3(dot(_EPS_P2O0.xyz, n), dot(_EPS_P2O1.xyz, n), dot(_EPS_P2O2.xyz, n));
    float3 tOS = float3(dot(_EPS_P2O0.xyz, tg), dot(_EPS_P2O1.xyz, tg), dot(_EPS_P2O2.xyz, tg));
    float nl = length(nOS);
    float tlen = length(tOS);
    float nOld = length(normalOS);
    float tOld = length(tangentOS);
    if (nl > 1e-6) normalOS = nOS * (nOld / nl);
    if (tlen > 1e-6) tangentOS = tOS * (tOld / tlen);
}

#endif // EPS_DEFORM_INCLUDED
