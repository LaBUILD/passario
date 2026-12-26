// Horizon: o fim de tarde no mar. O sol e o botao, a linha do horizonte e o espectro e o som corre pela agua.
#include "comum.hlsli"

float hash(float2 p){p=frac(p*float2(123.34,456.21));p+=dot(p,p+45.32);return frac(p.x*p.y);}
float ruido(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3.-2.*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+float2(1,1)),f.x),f.y);}
float nuvem(float2 p){return ruido(p)*.55+ruido(p*2.03+7.1)*.29+ruido(p*4.1+3.7)*.16;}
float banda(float u){return uSom.SampleLevel(liso,float2(clamp(u,.004,.996),.25),0).r;}
float eco(float u){return uSom.SampleLevel(liso,float2(clamp(u,.004,.996),.75),0).r;}
static float meia;                                                 // da coluna do sol até a borda mais distante, em alturas de janela

// o espectro mora na linha do horizonte: grave junto do sol, agudo nas pontas
float3 miragem(float x,float h){
  float u=abs(x)/meia,v=.02+u*.9,e=min(1.,pow(banda(v)*.4+(banda(v-.03)+banda(v+.03))*.3,.72)*1.3);
  float alt=.012+.085*e;
  return lerp(uL1*1.35,uL3*1.3,smoothstep(.2,1.,u))*exp(-h/alt*1.6)*(.12+e*1.9)*uAtv;
}

// x e h em alturas de janela; h conta a partir do horizonte
float3 ceu(float x,float h){
  float perto=exp(-x*x*1.5);
  float3 noite=lerp(float3(.050,.062,.115),float3(.010,.017,.042),smoothstep(0.,.62,h))+float3(.085,.036,.052)*exp(-h*8.)*(.35+.65*perto);
  float3 a=lerp(uL3*.60+uL1*.06,uL1*.62,smoothstep(.12,.85,perto)),b=uL3*.46,c=lerp(uL3,uL2,.60)*.30,d=uL2*.24+float3(.004,.007,.018);
  float3 dia=lerp(a,b,smoothstep(0.,.17,h));
  dia=lerp(dia,c,smoothstep(.09,.40,h));dia=lerp(dia,d,smoothstep(.30,.92,h));
  dia*=lerp(lerp(.40,.85,smoothstep(0.,.5,h)),1.,perto)*(.72+.75*uEn)*(1.-.50*uAtv*exp(-h*4.));
  float3 col=lerp(noite,dia,uLig);
  // nuvens finas e compridas, acesas por baixo
  float n=nuvem(float2(x*1.9+uT*.030+uMira.x*.03,h*10.+nuvem(float2(x*1.2-uT*.012,h*3.))*2.1));
  float corpo=smoothstep(.47-.12*uErr,.74,n)*smoothstep(.015,.10,h)*smoothstep(.80,.22,h);
  float3 acesa=lerp(uL3*.42,uL1*.78,perto*exp(-h*2.4))*(.75+.6*uEn);
  col=lerp(col,lerp(float3(.030,.034,.062),acesa,uLig),corpo*(.52+.2*uErr));
  return col;
}

float3 disco(float2 q,float nitido){
  float r=length(q),g=q.y*.5+.5,z=sqrt(max(0.,1.-r*r));
  float3 sol=lerp(uL3*1.25+uL1*.25,uL1*1.55+float3(.22,.17,.07),smoothstep(.02,.86,g));
  float calor=nuvem(float2(q.x*1.3+sin(uT*.21)*.6,q.y*3.2-uT*.22));     // faixas de calor subindo devagar
  sol*=1.+(calor-.5)*(.16+.42*uAtv)+uG*.32;
  sol*=lerp(.80,1.,z)*(.80+.55*uEn);
  float3 apagado=lerp(float3(.022,.028,.056),float3(.060,.062,.100),g)+float3(.15,.13,.18)*smoothstep(.93,.985,r);
  float3 c=lerp(apagado,sol,uLig);
  if(uCapa>.001){
    float2 e=q*1.02+(float2(calor,nuvem(q*2.3+4.))-.5)*(1.-uCapa)*1.1;
    float3 arte=uTemCapa>.5?uArte.SampleLevel(liso,float2(e.x*.5+.5,.5-e.y*.5),uLod.y).rgb:lerp(uL2,uL1,smoothstep(-.9,.9,e.y))*.8;
    arte=pow(arte,(float3)(2.2))*(1.02+.10*uG);
    float m=smoothstep(0.,.4,uCapa*1.5-(1.-calor)*.7-(1.-g)*.35);       // revela de cima para baixo, como foto no banho
    c=lerp(c,arte*.80+uL1*.05*smoothstep(.9,1.,r),m);
  }
  if(nitido>.5){
    // a logo em silhueta contra o sol; ao apontar durante a escuta, vira "parar"
    float2 logo=uLogo.SampleLevel(liso,float2(q.x,-q.y)/1.24+.5,uLod.x).rg;
    float2 k=abs(q)-.17;float d=length(max(k,0.))+min(max(k.x,k.y),0.)-.035,aa=1.4/uS;
    float marca=lerp(logo.r,smoothstep(aa,-aa,d),uPara)*uIc;
    c=lerp(c,lerp(float3(.20,.23,.34),uL3*.045+float3(.020,.010,.028),uLig),marca*lerp(.75,.93,uLig));
  }
  return c;
}

float3 mar(float2 q,float x,float d,float k){
  // d: distância abaixo do horizonte, em alturas de janela. Perspectiva: longe é fino, perto é largo
  float zz=1./(d*2.+.035),px=2.*zz*zz/uRes.y;
  float e=eco(d*1.35),onda=(eco(d*1.35-.022)-eco(d*1.35+.022))*uAtv;
  float forca=.50+uAtv*(.15+1.05*e);
  float2 n=(float2)(0);
  float f=2.6,am=.62;
  for(int i=0;i<4;i++){
    float vis=smoothstep(.62,.16,f*px);
    float2 p=float2(x*zz*f*.36+float(i)*9.7,zz*f-uT*(.30+.16*float(i)));
    n+=(float2(ruido(p),ruido(p+31.4))-.5)*am*vis;
    f*=2.15;am*=.66;
  }
  n*=forca;
  float esp=(d*uRes.y)/uS;                                  // a mesma distância, em raios do sol
  float3 refl=ceu(x+n.x*.10,abs(d*.95+n.y*.16)+.004)+miragem(x+n.x*.06,d*.8+abs(n.y)*.02)*.7;
  refl*=lerp((float3)(1),float3(.98,.70,.86),uLig*exp(-d*3.));       // longe, a agua puxa para o rosa
  float fres=lerp(.30,.86,exp(-d*4.2));
  float3 fundo=lerp(float3(.006,.010,.024),uL2*.055+uL3*.012,uLig);
  float3 col=lerp(fundo,refl,fres*(.62+.5*n.y));
  // o caminho do sol: o próprio disco (ou a capa) espelhado e quebrado pelas ondas
  float2 rp=float2(q.x+n.x*(.55+esp*1.05),-k+esp*.62+n.y*(.55+esp*.95));
  float dentro=smoothstep(1.10,.82,length(rp*float2(1./(1.+esp*.10),1.)));
  float3 luz=disco(clamp(rp,-.95,.95),0.);
  float some=exp(-esp*.46);
  col=lerp(col,luz*(.62+.55*uEn),dentro*some*(.80*uLig+.16)*lerp(1.,.86,uCapa));
  // brilhos soltos em volta do caminho, e a crista de cada ondulação que chega
  float faisca=smoothstep(.17,.42,n.y+n.x*.35)*exp(-abs(q.x)/(1.1+esp*.55));
  col+=uL1*faisca*some*uLig*(.22+.9*uEn);
  col+=lerp(uL1,uL3,.45)*max(onda,0.)*exp(-abs(x)*1.1)*(1.4+3.*n.y)*exp(-d*1.4)*uLig*.85;
  return col;
}

float4 main(float4 pos:SV_Position):SV_Target{
  float2 ponto=float2(pos.x,uRes.y-pos.y);   // y para cima, como nas formulas
  float4 o;
  float2 q=(ponto-uC)/(uS*(1.-.05*uPress));
  float alto=max(uAtv,uCapa),k=lerp(.52,.68,uLig)+.46*smoothstep(0.,.9,alto);   // o horizonte desce e o sol fica inteiro
  float hy=uC.y-k*uS,x=(ponto.x-uC.x)/uRes.y,h=(ponto.y-hy)/uRes.y;
  meia=max(uC.x,uRes.x-uC.x)/uRes.y;
  float r=length(q),umPx=1./uRes.y;
  float3 col;
  if(h>-umPx){
    float H=max(h,0.);
    col=ceu(x,H);
    // primeiras estrelas, só na hora azul
    float2 ce=ponto/uRes.y*64.,id=floor(ce);float s=hash(id);
    col+=float3(.75,.80,1.)*smoothstep(.10,.0,length(frac(ce)-.5-.3*(float2(hash(id+3.),hash(id+9.))-.5)))*step(.968,s)*smoothstep(.12,.5,H)*(1.-uLig)*(.10+.35*hash(id+5.));
    // ar dourado em volta do sol e, na escuta, halos largos que se afastam
    float fora=max(r-1.,0.);
    col+=uL1*uLig*(.20+.75*uEn)*(exp(-fora*2.3)*.42+exp(-fora*.55)*.16);
    col+=lerp(uL1,uL3,.4)*eco(fora*.17)*exp(-fora*.62)*.16*uAtv;
    col+=uL1*exp(-H*17.)*exp(-x*x*2.2)*(.22+.35*uEn)*uLig;
    col+=miragem(x,H);
    float aa=1.5/uS;
    col=lerp(col,disco(q,1.),smoothstep(1.+aa,1.-aa,r));
  }
  if(h<umPx){
    float3 m=mar(q,x,max(-h,0.),k);
    col=h>-umPx?lerp(m,col,smoothstep(-umPx,umPx,h)):m;
  }
  // bruma na linha: some com a dureza do encontro entre céu e mar. Ao separar a voz, ela sobe e se abre
  float br=exp(-abs(h)*(85.-52.*uIso*(1.-uIso)*4.));
  col=lerp(col,lerp(float3(.060,.062,.100),uL1*.55+uL3*.12,uLig)*lerp(.55,1.,exp(-x*x*1.2)),br*(.42+.35*uIso*(1.-uIso)*4.)*step(1.,max(r,step(h,0.)*2.)));
  col=lerp(col,(float3)(dot(col,float3(.3,.55,.15)))*float3(.92,.90,1.10),uErr*.66)*(1.-.28*uErr);
  o=float4(min(col,(float3)(16.)),1.);
  return o;
}
