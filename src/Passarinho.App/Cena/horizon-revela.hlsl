// Horizon, revelacao: filme colorido antigo.
#include "comum.hlsli"

float hs(float2 p){uint2 v=(uint2)((int2)(p))*uint2(1664525u,22695477u)+1013904223u;v.x+=v.y*1664525u;v.y+=v.x*1664525u;v^=v>>16u;v.x+=v.y*1664525u;return float((v.x^(v.x>>16u))&65535u)/65535.;}
float3 filme(float3 x){return clamp((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14),0.,1.);}
float4 main(float4 pos:SV_Position):SV_Target{
  float2 ponto=float2(pos.x,uRes.y-pos.y);   // y para cima, como nas formulas
  float4 o;float2 u=ponto/uRes,x=1./uRes,c0=u-.5;
// lente antiga: nítida no meio, um pouco mole e com as cores desencontradas nas bordas
float b=dot(c0,c0);float2 ds=c0*b*.0042;
float3 m=float3(QUADRO(uTex,u+ds).r,QUADRO(uTex,u).g,QUADRO(uTex,u-ds).b);
float3 v=(QUADRO(uTex,u+x*float2(1.3,.6)).rgb+QUADRO(uTex,u+x*float2(-1.3,-.6)).rgb+QUADRO(uTex,u+x*float2(-.6,1.3)).rgb+QUADRO(uTex,u+x*float2(.6,-1.3)).rgb)*.25;
m=lerp(m,v,.22+b*.9);
float3 bl=QUADRO(uBloom,u).rgb;
m+=bl*float3(.26,.13,.075);                                   // halo do filme: a luz forte vaza em vermelho
m*=uLuz*lerp(1.,.60,smoothstep(.10,.62,b))*lerp(1.,.42,smoothstep(.82,.97,u.y));   // o alto escurece, e a barra da janela se le
float mx=max(max(m.r,m.g),max(m.b,1e-4));
m=lerp(filme(m),m*filme((float3)(mx)).r/mx,.55*smoothstep(.25,.9,mx));
m=pow(m,(float3)(1./2.2));
float l=dot(m,float3(.3,.59,.11));
m=lerp((float3)(l),m,.94);
m+=float3(-.012,.004,.022)*(1.-l)*(1.-l)+float3(.020,.004,-.022)*smoothstep(.35,.9,l);
m=lerp(float3(.040,.046,.078),float3(.992,.958,.895),m);         // nem preto puro, nem branco puro
float tempo=floor(uSem*.16);                                // o grão troca devagar, como projeção
float2 gp=ponto+tempo*float2(17.3,9.1);
float g=(hs(gp)*2.+hs(gp+float2(1,0))+hs(gp+float2(0,1)))*.25-.5;
m+=g*lerp(.085,.045,smoothstep(.15,.85,l));
float vaza=smoothstep(.34,.0,u.x+.10*sin(u.y*2.4+.6))*smoothstep(.05,.9,u.y);
m=1.-(1.-m)*(1.-float3(.30,.105,.045)*vaza*.42*smoothstep(.0,.5,uLuz));
o=naTela(m);  return o;
}
