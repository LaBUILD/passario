// Brilho: reduz pela metade. No primeiro passo, so a luz forte entra.
#include "comum.hlsli"
float4 main(float4 pos : SV_Position) : SV_Target
{
  float2 u = pos.xy * 2. * uPx;
  float3 c = uTex.SampleLevel(liso, u, 0).rgb * 4.;
  c += uTex.SampleLevel(liso, u + uPx, 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(-1, 1), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(1, -1), 0).rgb + uTex.SampleLevel(liso, u - uPx, 0).rgb;
  c /= 8.;
  if (uCorte > 0.) { float l = max(c.r, max(c.g, c.b)); c *= smoothstep(uCorte * .45, uCorte * 1.6, l); c = min(c, (float3)6.); }
  return float4(c, 1.);
}
