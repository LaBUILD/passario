// Waves: lente de vidro com liquido luminoso, laminas de espectro e um disco de laca que grava o que ouve. Uma unica luz, a do nucleo, ilumina tudo.
#include "comum.hlsli"

static const float PI=3.14159265, R0=1.30, R1=1.74, HM=.98, NB=54., ARO=1.19;

float hash(float2 p){p=frac(p*float2(123.34,456.21));p+=dot(p,p+45.32);return frac(p.x*p.y);}
float ruido(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3.-2.*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+float2(1,1)),f.x),f.y);}
float banda(float u){return uSom.SampleLevel(liso,float2(clamp(u,.004,.996),.25),0).r;}
float eco(float u){return uSom.SampleLevel(liso,float2(clamp(u,.004,.996),.75),0).r;}

// estúdio escuro: um softbox grande no alto, uma tira fina na lateral. É o que dá corpo ao vidro e ao metal.
float3 estudio(float3 d,float larg=.035){
  d.xy-=uMira*.22;
  float2 q=d.xy/max(d.z+.35,.05);
  float cx=smoothstep(.72,.30,abs(q.x+.28)),cy=smoothstep(.19,.09,abs(q.y-.62));
  float caixa=cx*cy*(.55+.45*smoothstep(-.7,.2,q.x));
  float tira=.035/larg*smoothstep(larg,.0,abs(q.x-.98+q.y*.22))*smoothstep(.75,.1,abs(q.y+.05));
  float chao=smoothstep(.5,-.6,d.y)*.02;
  return float3(.80,.91,1.)*(caixa*1.0+tira*.55+chao)+float3(.008,.015,.023)*(1.+d.y);
}

// altura do conjunto: aro usinado e lâminas. A lente é resolvida à parte.
float altura(float2 p){
  float r=length(p);
  if(r<.985||r>R1)return 0.;
  if(r<ARO){float x=(r-.985)/(ARO-.985)*2.-1.;return .16*(1.-x*x*x*x);}
  if(r<R0)return 0.;
  float u=abs(atan2(p.x,p.y))/PI*NB,c=floor(u);
  if(abs(frac(u)-.5)>.33)return 0.;
  float v=(c+.5)/NB;
  return .045+uAtv*.93*min(1.,(1.5-.85*smoothstep(.0,.55,v))*pow(banda(v),1.12));   // coroa: o grave atrás é o mais alto
}

// projeção de óleo e tinta: dobras sucessivas do espaço, empurradas pela música
float4 liquido(float2 p,float t,float a){
  float2 q=p*1.25;
  for(float i=1.;i<8.;i++){
    q+=a/i*float2(sin(i*1.32*q.y+t*.62+i*1.9),cos(i*1.21*q.x-t*.55+i*2.7));
    q=float2(.921*q.x-.389*q.y,.389*q.x+.921*q.y);
  }
  float f=.5+.5*sin(q.x*1.3+q.y*.9),g=.5+.5*sin(q.x*.8-q.y*1.6+1.7);
  float veia=pow(1.-abs(2.*f-1.),9.);
  return float4(f,g,veia,q.x);
}

float3 lente(float3 hit,float3 N,float3 rd){
  float r=length(hit.xy);
  float3 rf=refract(rd,N,1./1.46);
  float2 fundo=hit.xy+rf.xy*((hit.z+.42)/-rf.z),meio=hit.xy+rf.xy*((hit.z+.10)/-rf.z);
  float en=uEn,resp=uLig*(1.-uAtv);
  // dois planos de líquido, com paralaxe entre eles
  float amp=.62+.5*uMed+.25*uG;
  float4 A=liquido(fundo*(1.-.10*uG),uT,amp),B=liquido(meio*1.5+3.7,uT*1.3+9.,amp*.8);
  float3 cor=lerp(uL1*1.25,uL3,smoothstep(.42,.95,A.y));
  cor=lerp(cor,uL2,smoothstep(.55,.98,A.x)*.9);
  float relevo=A.x*.55+A.y*.6;
  cor*=.10+1.5*pow(smoothstep(.05,.95,relevo),1.6);
  cor+=(uL1*1.6+.25)*A.z*(.35+2.6*uAgu)+float3(1.,.90,.74)*pow(A.z,3.)*(.35+1.8*uBat);
  cor+=uL1*exp(-dot(fundo,fundo)*3.4)*(.35+1.5*uG);          // miolo incandescente atrás da tinta
  float oleo=smoothstep(.60,.72,B.x);                       // manchas de óleo mais perto do vidro
  cor*=1.-.62*oleo;
  cor+=lerp(uL1,uL2,.4)*smoothstep(.07,.0,abs(B.x-.66))*.42*(.3+B.y);
  float perfil=pow(max(0.,1.-dot(fundo,fundo)*.80),1.25);
  float3 ativo=cor*perfil*(.55+1.45*en);
  // em espera: uma brasa funda, respirando
  float poca=exp(-dot(fundo,fundo)*(11.-9.*en));
  float3 brasa=(lerp(uL3,uL1,poca)*1.25*poca*(.25+.95*A.x)+uL1*A.z*.45*sqrt(poca)+uL2*.16*(.3+A.y)*exp(-dot(meio,meio)*2.))*(.35+1.7*en);
  float3 c=lerp(brasa*resp,ativo,uAtv);
  // a fala, quando separada, é a tinta clara que se junta e escorre para a borda
  float fala=smoothstep(.16,.0,abs(r-lerp(.15,1.05,uIso)-.22*(A.x-.5)))*uIso*(1.-uIso)*4.;
  c=lerp(c,float3(.30,.62,.72)*(.35+1.5*B.z+.8*A.y),fala*.85);
  // a capa se forma a partir do líquido
  if(uCapa>.001){
    float2 e=lerp(meio,hit.xy*1.03,uCapa)+(float2(A.x,A.y)-.5)*(1.-uCapa)*1.3;
    float3 arte=uTemCapa>.5?uArte.SampleLevel(liso,float2(e.x*.5+.5,.5-e.y*.5),uLod.y).rgb:lerp(uL2,uL1,smoothstep(-.9,.9,e.y+.35*(A.x-.5)))*.8;
    arte=pow(arte,(float3)(2.2))*(1.+.10*uG);
    float m=smoothstep(0.,.35,uCapa*1.5-(1.-A.x)*.7-r*.25);
    c=lerp(c,arte*(.62-.18*smoothstep(.90,1.,r)),m);
  }
  c*=1.-.35*uErr;
  // espessura do vidro na borda e luz presa nela
  float bor=smoothstep(lerp(.80,.94,uCapa),1.,r);             // com capa a sombra é fina, para não comer a arte
  c*=1.-.72*bor;
  float cau=pow(.5+.5*sin(atan2(hit.y,hit.x)*2.+uT*.25+A.x*2.),3.);          // cáustica: a luz se junta em dois arcos da borda
  c+=lerp(uL1,uL2,.2)*smoothstep(.90,.965,r)*smoothstep(1.,.965,r)*(.01+1.0*en*cau+.03*en)*uLig*(1.-.6*uCapa);
  // a logo gravada no vidro (r: traço, g: halo), que vira "parar"
  float2 i=hit.xy;
  float2 logo=uLogo.SampleLevel(liso,float2(i.x,-i.y)/1.24+.5,uLod.x).rg;
  float2 k=abs(i)-.17;float d=length(max(k,0.))+min(max(k.x,k.y),0.)-.035,aa=1.4/uS;
  float2 marca=lerp(logo,float2(smoothstep(aa,-aa,d),exp(-max(d,0.)*13.)),uPara)*uIc;
  c*=1.-.94*smoothstep(0.,.5,marca.g)*(1.-uPara);                              // o vidro escurece atrás da logo, para ela destacar
  float3 acesa=lerp(uL1*1.25,float3(1.,.90,.76)*1.55,uPara);
  c=lerp(c,lerp(float3(.17,.22,.27),acesa,uLig),marca.r*(.6+.4*uLig));
  c+=uL1*marca.g*smoothstep(.62,.35,marca.g)*.42*uLig;      // só por fora: os óculos ficam escuros
  // reflexo do estúdio
  float3 rl=reflect(rd,N);float fr=.04+.96*pow(1.-max(dot(-rd,N),0.),5.);
  c+=estudio(rl)*(fr*3.4+.022)*(1.-.45*uCapa);
  return c;
}

float3 metal(float3 p,float3 rd,float3 N){
  float a=atan2(p.y,p.x);
  float3 T=float3(-sin(a),cos(a),0.);
  float esc=(ruido(float2(length(p.xy)*150.,a*3.))-.5)*smoothstep(60.,160.,uS);       // escovado circular
  float3 n=normalize(N+float3(p.xy/length(p.xy),0.)*esc*.22);
  float3 rl=reflect(rd,n);
  float3 c=estudio(rl,clamp(45./uS,.035,.4))*.42;          // no aro a tira reflete mais fina que um pixel: alarga e enfraquece, senão vira pontinhos
  float3 H=normalize(normalize(float3(-.45,.75,.9))-rd);
  c+=float3(.75,.85,.9)*pow(max(0.,1.-pow(dot(T,H),2.)),70.)*.20;
  float3 H2=normalize(normalize(float3(.8,-.3,.7))-rd);
  c+=float3(.75,.85,.9)*pow(max(0.,1.-pow(dot(T,H2),2.)),120.)*.09;
  // a luz da lente bate na face interna
  float dentro=max(0.,dot(N,-float3(p.xy/length(p.xy),0.)));
  float cau=pow(.5+.5*sin(a*2.+uT*.25+.6),2.);
  c=min(c,(float3)(.55))+lerp(uL3,uL1,.35+.65*cau)*dentro*dentro*(.03+.95*uEn)*(.18+1.1*cau)*uLig;
  return c+float3(.006,.008,.009);
}

float3 lamina(float3 p,float3 rd,float h,bool topo){
  float u=abs(atan2(p.x,p.y))/PI*NB,c=(floor(u)+.5)/NB,r=length(p.xy);
  float2 dir=p.xy/r;
  float e=banda(c),z=p.z/max(h,.001);
  float3 L=lerp(uL1,uL3,smoothstep(.15,.75,c));
  L=lerp(L,uL2,smoothstep(.62,1.,c)*.75);
  float vozB=smoothstep(.24,.34,c)*smoothstep(.64,.52,c);
  L=lerp(L,float3(.55,.85,.92)*.8,vozB*uIso*(1.-uIso*.4));
  float face=clamp(-dot(rd.xy,dir)*3.+.5,0.,1.);
  // acrílico fumê: a luz entra pela base, do lado do núcleo, e se perde na subida
  float pe=exp(-p.z*2.3),dentro=1.-smoothstep(R0,R1,r)*.75;
  float3 col=float3(.008,.014,.021);
  float forca=uLig*(.05+uEn*.34+uAtv*e*.62);
  if(topo){
    float beira=smoothstep(.05,.0,r-R0)+smoothstep(.40,.5,abs(frac(u)-.5)*1.5)*.5;
    col+=L*forca*(.22*dentro+.75*beira*dentro)*(.35+.65*pe);
    col+=estudio(reflect(rd,float3(0,0,1)))*.06+float3(.75,.85,.9)*.010*smoothstep(R1,R0,r)*(1.-.6*uAtv);
  }else{
    float interna=smoothstep(R0+.03,R0+.005,r),lateral=smoothstep(R0,R0+.03,r)*smoothstep(R1,R1-.03,r);
    float3 N=lerp(float3(interna>.5?-dir:dir,0.),float3(-dir.y,dir.x,0.)*sign(frac(u)-.5)*sign(p.x+1e-5),lateral);
    col+=L*forca*(interna*1.5+.30*smoothstep(R1,R0,r)+.05)*(.10+1.25*pe*pe);
    col+=(L+.12)*forca*smoothstep(.045,.0,h-p.z)*1.1*smoothstep(.05,.14,h);                 // aresta de cima acende
    col+=estudio(reflect(rd,N))*.05;
  }
  return col;
}

float3 piso(float2 p,float3 rd){
  float r=length(p),a=atan2(p.x,p.y),ua=abs(a)/PI;
  float2 dir=p/max(r,.001);
  float3 col=float3(.0036,.0078,.0125);
  if(r<R0+.02){                                             // canaleta entre o aro e as lâminas
    return col*.4+lerp(uL3,uL1,.6)*uLig*(.02+uEn*.42)*pow(smoothstep(1.33,1.17,r),1.6);
  }
  float dist=r-R1;
  // ondas: o que tocou há pouco, propagando do centro para fora
  float k=(r-1.6)*.19;
  float e0=eco(k),onda=(eco(k-.016)-eco(k+.016))*uAtv;
  // sulcos: espiral de verdade, deslocada pelo som gravado
  float vivo=smoothstep(uGrav+.05,uGrav-.05,r/6.);
  float dens=26.,g=r*dens+a/(2.*PI)+(e0*1.5*sin(a*9.+r*7.)+e0*e0*1.3*sin(a*23.-r*11.))*vivo*uAtv*smoothstep(0.,.4,dist);
  float fw=dens*1.2/uS,aten=smoothstep(.75,.2,fw);
  float faixa=.6+.4*ruido(float2(floor(g)*.37,3.));
  float fora=smoothstep(-.02,.06,dist);                     // debaixo das lâminas não há sulco nem reflexo: nos vãos eles viravam pontilhado
  float sul=sin(g*2.*PI)*aten*faixa*fora;
  float3 N=normalize(float3(dir*(sul*(.05+.13*vivo)-onda*1.25),1.));
  float3 V=-rd;
  // luz do núcleo rasando a laca
  float3 Lc=normalize(float3(-p,.62)),H=normalize(Lc+V);
  float cai=1./(1.+dist*dist*1.1);
  float esp=(banda(ua-.02)+banda(ua)+banda(ua+.02))*.333;
  float3 L=lerp(lerp(uL1,uL3,smoothstep(.15,.75,ua)),uL2,smoothstep(.62,1.,ua)*.75);
  float brilho=pow(max(dot(N,H),0.),46.);
  float acende=uLig*(.10+uEn*.9);
  col+=L*brilho*acende*(.55+1.6*esp*uAtv)*cai*.85;
  col+=L*acende*cai*exp(-dist*.95)*(.05+.16*max(sul,0.)*(.5+e0));
  // reflexo comprido de cada lâmina na laca
  float cel=ua*NB,lam=smoothstep(.5,.2,abs(frac(cel)-.5)),alc=.10+banda((floor(cel)+.5)/NB)*1.15*uAtv;
  float nit=exp(-dist*1.6);
  col+=L*uLig*(.02+uEn*.35)*exp(-dist/alc)*lerp(.6,lam,nit)*(.4+.6*(.5+.5*sul));
  // crista das ondas
  col+=L*pow(max(onda,0.),1.4)*uLig*cai*(1.+.9*sul)*1.5;
  // leque de luz do estúdio nos sulcos, como em qualquer vinil
  float3 T=float3(dir.y,-dir.x,0.);
  float3 H1=normalize(normalize(float3(-.55+uMira.x*.3,.8+uMira.y*.3,1.1))+V),H3=normalize(normalize(float3(.9,-.5,.9))+V);
  float an=pow(max(0.,1.-pow(dot(T,H1),2.)),160.)*.05+pow(max(0.,1.-pow(dot(T,H3),2.)),260.)*.022;
  an*=fora;
  col+=float3(.70,.86,.92)*an*(.35+.65*faixa)*(.6+.4*sul)*smoothstep(7.,2.,r);
  // sombra de contato do conjunto
  col*=lerp(.35,1.,smoothstep(0.,.35,dist))+uEn*.4;
  return col;
}

float3 cena(float2 q){
  float D=7.5,tl=uTilt+uMira.y*.05,yw=uMira.x*.06;
  float st=sin(tl),ct=cos(tl);
  float3 ro=D*float3(sin(yw)*ct,-st,ct*cos(yw)),f=-normalize(ro);
  float3 dx=normalize(cross(f,float3(0,1,0))),dy=cross(dx,f);
  ro+=(float3)(0.);
  float3 rd=normalize(f*D+dx*q.x+dy*q.y);
  float3 col;
  float tP=-ro.z/rd.z,tHit=tP;float3 chao=ro+rd*tP;
  bool bateu=false;
  // só percorre o relevo quem pode cruzar o conjunto
  float tA=(HM-ro.z)/rd.z;float3 pa=ro+rd*tA;
  float2 ab=chao.xy-pa.xy;float pr=clamp(-dot(pa.xy,ab)/max(dot(ab,ab),1e-5),0.,1.);
  if(length(pa.xy+ab*pr)<R1+.01){
    float hm=.16+uAtv*.84;tA=(hm-ro.z)/rd.z;
    float dt=(tP-tA)/44.,t=tA+dt*.5;
    for(int i=0;i<44;i++){
      float3 p=ro+rd*t;
      if(p.z<altura(p.xy)){bateu=true;break;}
      t+=dt;
    }
    if(bateu){
      float lo=t-dt,hi=t;
      for(int i=0;i<9;i++){float m=.5*(lo+hi);float3 p=ro+rd*m;if(p.z<altura(p.xy))hi=m;else lo=m;}
      tHit=hi;
    }
  }
  // lente: calota esférica
  float hc=.30,Rs=(1.+hc*hc)/(2.*hc),zc=hc-Rs+.05-uPress*.07;
  float3 oc=ro-float3(0,0,zc);float b=dot(oc,rd),c=dot(oc,oc)-Rs*Rs,dd=b*b-c;
  float tL=dd>0.?-b-sqrt(dd):1e9;float3 pl=ro+rd*tL;
  if(tL<tHit&&length(pl.xy)<.998){
    col=lente(pl,normalize(pl-float3(0,0,zc)),rd);
  }else if(bateu){
    float3 p=ro+rd*tHit;float r=length(p.xy);
    if(r<ARO+.02){
      float x=(r-.985)/(ARO-.985)*2.-1.;
      col=metal(p,rd,normalize(float3(p.xy/r*(3.9*x*x*x),1.)));
    }else{
      // topo ou lado: um passo atrás ainda estava sobre a mesma lâmina?
      col=lamina(p,rd,altura(p.xy),altura(p.xy-rd.xy*.004)>.02);
    }
  }else col=piso(chao.xy,rd);
  // ar levemente enfumaçado ao redor da luz
  float dq=length(q);
  col+=uL1*uLig*uEn*(.030*exp(-dq*.75)+.012*exp(-dq*.3))*(1.-.5*uCapa);
  col=lerp(col,(float3)(dot(col,float3(.3,.55,.15)))*float3(1.25,.42,.32),uErr*.62);
  return min(col,(float3)(24.));
}

float4 main(float4 pos:SV_Position):SV_Target{
  float2 ponto=float2(pos.x,uRes.y-pos.y);   // y para cima, como nas formulas
  float2 q=(ponto-uC)/uS;
  float r=length(q);
  if(r<.75||r>lerp(1.95,2.6,uAtv))return float4(cena(q),1.);
  // aro e lâminas têm detalhes mais finos que um pixel: quatro amostras, com peso menor para as muito claras
  static const float2 A[4]={float2(.125,.375),float2(-.375,.125),float2(.375,-.125),float2(-.125,-.375)};
  float3 s=0.;float w=0.;
  for(int i=0;i<4;i++){float3 c=cena(q+A[i]/uS);float k=1./(1.+max(c.r,max(c.g,c.b)));s+=c*k;w+=k;}
  return float4(s/w,1.);
}
