// Brilho: volta ao dobro do tamanho, somando ao nivel de cima.
#include "comum.hlsli"
float4 main(float4 pos : SV_Position) : SV_Target
{
  float2 u = pos.xy * .5 * uPx; float3 c = 0;
  c += uTex.SampleLevel(liso, u + uPx * float2(-1, 0), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(1, 0), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(0, 1), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(0, -1), 0).rgb;
  c += 2. * (uTex.SampleLevel(liso, u + uPx * float2(.5, .5), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(-.5, .5), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(.5, -.5), 0).rgb + uTex.SampleLevel(liso, u + uPx * float2(-.5, -.5), 0).rgb);
  return float4(c / 12. * uPeso, 1.);
}
