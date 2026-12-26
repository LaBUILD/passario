// Waves, revelacao: soma o brilho, expoe pela luz e poe um grao fino.
#include "comum.hlsli"

float h(float2 p){p=frac(p*float2(443.897,441.423));p+=dot(p,p.yx+19.19);return frac((p.x+p.y)*p.x);}
float3 filme(float3 x){return clamp((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14),0.,1.);}
float3 pega(float2 u){return min(QUADRO(uTex,u).rgb,(float3)(4.));}
float lu(float3 c){float l=dot(c,float3(.3,.59,.11));return sqrt(l/(1.+l));}
float4 main(float4 pos:SV_Position):SV_Target{
  float2 ponto=float2(pos.x,uRes.y-pos.y);   // y para cima, como nas formulas
  float4 o;float2 u=ponto/uRes,x=1./uRes;
float3 m=QUADRO(uTex,u).rgb;float a=lu(pega(u+x*float2(-1,1))),b=lu(pega(u+x)),d=lu(pega(u-x)),e=lu(pega(u+x*float2(1,-1))),l=lu(m);
float lo=min(l,min(min(a,b),min(d,e))),hi=max(l,max(max(a,b),max(d,e)));
float r=length((ponto-uC)/uS);
if(hi-lo>.03&&(r<.75||r>lerp(1.95,2.6,uAtv))){                // aro e lâminas já chegam suavizados da cena; aqui os vãos finos virariam pontilhado
float2 g=float2((a+b)-(d+e),(a+d)-(b+e));g=clamp(g/(min(abs(g.x),abs(g.y))+.015),-8.,8.)*x;
float3 n1=.5*(QUADRO(uTex,u-g*.166).rgb+QUADRO(uTex,u+g*.166).rgb),n2=n1*.5+.25*(QUADRO(uTex,u-g*.5).rgb+QUADRO(uTex,u+g*.5).rgb);float k=lu(n2);m=k<lo||k>hi?n1:n2;}
float3 c=m+QUADRO(uBloom,u).rgb*.20;
float v=length((u-uC/uRes)*float2(uRes.x/uRes.y,1.)*.8);
c*=uLuz*lerp(1.,.55,smoothstep(.35,1.25,v));
c*=.95;float mx=max(max(c.r,c.g),max(c.b,1e-4));
c=lerp(filme(c),c*filme((float3)(mx)).r/mx,.8*smoothstep(.25,.9,mx));                // expõe pela luz, não canal a canal: o dourado não vira limão
c=pow(c,(float3)(1./2.2));
c+=(h(ponto+uSem)-.5)*.018;                      // grão fino, também evita faixas no degradê
o=naTela(c);  return o;
}
