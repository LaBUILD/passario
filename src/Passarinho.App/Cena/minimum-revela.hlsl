// Minimum, revelacao: um brilho curto em volta da linha. A capa sai como entrou.
#include "comum.hlsli"

float4 main(float4 pos:SV_Position):SV_Target{
  float2 ponto=float2(pos.x,uRes.y-pos.y);   // y para cima, como nas formulas
  float4 o;float2 p=ponto,u=p/uRes;float4 m=QUADRO(uTex,u);
float3 c=m.rgb+QUADRO(uBloom,u).rgb*.15*(1.-m.a);
float mx=max(max(c.r,c.g),max(c.b,1e-4));
float3 forte=c/mx+(1.-c/mx)*(1.-exp(-max(mx-1.,0.)*.22));
c=lerp(mx>1.?forte:c,m.rgb,m.a);
float r=frac(52.9829189*frac(dot(p,float2(.06711056,.00583715))))-.5;
o=naTela(pow(c*lerp(1.,uLuz,.5),(float3)(1./2.2))+r/255.);  return o;
}
