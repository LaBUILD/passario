// Minimum: uma peca de metal preto e uma linha de luz em volta, na cor que a pessoa escolheu.
#include "comum.hlsli"

float hash(float2 p){uint2 v=(uint2)((int2)(p))*uint2(1664525u,22695477u)+1013904223u;v.x+=v.y*1664525u;v.y+=v.x*1664525u;v^=v>>16u;v.x+=v.y*1664525u;return float((v.x^(v.x>>16u))&65535u)/65535.;}
float banda(float u){return uSom.SampleLevel(liso,float2(clamp(u,.004,.996),.25),0).r;}
float eco(float u){return uSom.SampleLevel(liso,float2(clamp(u,.004,.996),.75),0).r;}

// a forma do botão: círculo que vira o quadrado da capa. A linha e os anéis são a mesma forma, afastada
float forma(float2 q,float k){
  float raio=lerp(1.,.03,k);float2 d=abs(q)-(1.-raio);
  return length(max(d,0.))+min(max(d.x,d.y),0.)-raio;
}
// a linha vibra como um aro tocado: grave em curvas largas, agudo em ondulação fina
float vibra(float th,float fase){
  float d=0.;
  for(int i=0;i<12;i++){
    float n=float(i),lado=i%2==0?1.:-1.,voltas=2.+floor(n*1.5+n*n*.22);          // 2 a 45 ondulações na volta
    d+=banda((n+.5)/12.)*(i<2?.55:.62/(1.+.07*n))*cos(voltas*th+lado*uT*(.55+.22*n)+n*1.7+fase);
  }
  return .18*tanh(d*1.9);
}
// traço de espessura constante, mesmo onde a curva inclina
float traco(float f,float larg){float g=max(length(float2(ddx(f),ddy(f))),1e-5);return clamp(larg*.5+.5-abs(f)/g,0.,1.);}

float4 main(float4 pos:SV_Position):SV_Target{
  float2 ponto=float2(pos.x,uRes.y-pos.y);   // y para cima, como nas formulas
  float4 o;
  float2 q=(ponto-uC)/uS;
  float k=smoothstep(0.,1.,uCapa),th=atan2(q.y,q.x+1e-6),px=1./uS;                 // o 1e-6 evita atan2(0,0) no pixel do centro, que virava um ponto branco
  float corpo=forma(q/(1.-.025*uPress),k),fora=forma(q,k);
  float grao=hash(floor(ponto));                                      // jateado: o metal só aparece onde a luz bate
  float2 luz=normalize(float2(-.35+uMira.x*.25,1.));

  // a linha é um filamento: a única luz da cena
  float folga=lerp(.22+.05*(uBri-1.),.075,k),amp=uAtv*lerp(1.,.22,k),largo=max(1.5,uS*.0135);
  float onda=vibra(th,0.)*amp,f=fora-folga-onda;
  float abre=lerp(1.,smoothstep(-.05,.05,abs(atan2(sin(th+.785),cos(th+.785)))-.34),uErr);   // no erro, ela se rompe embaixo
  float forca=uLig*lerp(.50*uBri,.85+1.1*uG,uAtv);
  float3 L=uL1*forca*lerp(.12,1.,abre);

  // a chapa: a luz da linha escorre por ela e acende o grão e dois sulcos torneados
  float dl=abs(f);
  float3 col=float3(.00099,.00099,.00120)+L*(.052*exp(-dl*11.)+.0135*exp(-dl*2.6))*(.72+.56*grao);
  float solta=1.-k,b1=smoothstep(.12,.85,eco(.10))*uAtv,b2=smoothstep(.12,.85,eco(.26))*uAtv;
  col+=L*solta*(traco(fora-.46,1.3)*(.055+.60*b1)+traco(fora-.70,1.3)*(.022+.34*b2));
  col*=1.-.55*solta*(traco(fora-.46+px*1.6,1.6)+traco(fora-.70+px*1.6,1.6));

  float linha=traco(f,largo),miolo=traco(f,largo*.45);
  col=lerp(col,lerp((float3)(.115)*(.8+.4*grao),lerp(uL1,(float3)(1),.12*miolo)*(.62+.85*forca),uLig),linha*lerp(1.,smoothstep(.45,.55,abre),step(.01,uErr)));
  // separando a voz: uma segunda linha, clara, descola da primeira e some
  float voz=uIso*(1.-uIso)*4.,fv=fora-folga-.02-uIso*.62-vibra(th,2.)*amp*.8;
  col+=(float3)(.9)*voz*(traco(fv,largo*.8)*.9+.018*exp(-abs(fv)*9.));

  // o botão: metal preto, côncavo, com chanfro polido e um vão até a chapa
  col=lerp((float3)(0),col,smoothstep(.030,.030+px*1.5,corpo));
  float cava=dot(q,-luz)*.5+.5;
  float2 e=(q+luz*.42)*float2(.85,1.25);
  float3 peca=lerp(float3(.0035,.0035,.0040),float3(.0150,.0150,.0165),cava*cava)+float3(.0200,.0200,.0215)*exp(-dot(e,e)*2.6);   // a janela do estúdio, no fundo da cavidade
  peca*=(.80+.40*grao)*(1.+uG*.35);
  float funda=min(corpo,0.);
  peca+=L*(.085*exp(funda*9.)+.012*exp(funda*2.4))*(.75+.5*grao);               // a linha rasa a borda e entra na cavidade
  float chanfro=smoothstep(-.042,-.032,corpo),perto=exp(-max(folga+onda,0.)*4.5);
  float3 borda=lerp((float3)(.006),float3(.150,.150,.158),pow(max(dot(normalize(q+1e-4),luz)*.5+.5,0.),3.))+L*.75*perto;
  peca=lerp(peca,borda,chanfro);
  peca*=1.-.45*smoothstep(.012,0.,abs(corpo+.044));

  // a logo é encaixada: aresta acesa de um lado, sombra do outro
  float2 u=float2(q.x,-q.y)/1.24+.5,dz=float2(luz.x,-luz.y)*.0075;
  float logo=uLogo.SampleLevel(liso,u,uLod.x).r,aresta=uLogo.SampleLevel(liso,u-dz,uLod.x).r-uLogo.SampleLevel(liso,u+dz,uLod.x).r;
  float2 b=abs(q)-.17;float d=length(max(b,0.))+min(max(b.x,b.y),0.)-.015,pare=smoothstep(px,-px,d);
  float marca=lerp(logo,pare,uPara)*uIc;
  peca*=1.-.55*max(-aresta,0.)*(1.-logo)*(1.-uPara)*uIc;
  float3 prata=lerp((float3)(.052),lerp((float3)(.36),(float3)(.70),smoothstep(-.55,.55,q.y)),uLig)*(.93+.14*grao);
  prata+=(L*.10+(float3)(.10)*uLig)*aresta*(1.-uPara);
  peca=lerp(peca,max(prata,0.),marca);

  // a capa abre do centro, inteira e com as cores originais; o alfa avisa a revelação para não mexer nela
  float capa=0.;
  if(uCapa>.001){
    float3 arte=uTemCapa>.5?pow(uArte.SampleLevel(liso,float2(q.x*.5+.5,.5-q.y*.5),uLod.y).rgb,(float3)(2.2)):lerp(uL2,uL1,q.y*.5+.5);
    capa=smoothstep(px,-px,length(q)-1.5*smoothstep(.1,1.,uCapa)+px);
    peca=lerp(peca,arte,capa);
  }
  float dentro=smoothstep(px,-px,corpo);
  col=lerp(col,peca,dentro);
  o=float4(col,capa*dentro);
  return o;
}
