// O que todas as cenas recebem. A ordem tem de bater com Motor.Uniformes.
cbuffer Cena : register(b0)
{
  float2 uRes, uC;
  float2 uMira; float uS, uTilt;
  float uT, uG, uLig, uAtv;
  float uEn, uBat, uMed, uAgu;
  float uCapa, uTemCapa, uIso, uErr;
  float uIc, uPara, uGrav, uPress;
  float3 uL1; float uBri;
  float3 uL2; float uLuz;
  float3 uL3; float uSem;
  float2 uPx; float uCorte, uPeso;
  float2 uLod, uSobra;
};
Texture2D uSom : register(t0);    // linha de cima: espectro; de baixo: eco
Texture2D uArte : register(t1);
Texture2D uLogo : register(t2);   // r: traco, g: halo
Texture2D uTex : register(t3);
Texture2D uBloom : register(t4);
SamplerState liso : register(s0);
#define QUADRO(t,u) t.SampleLevel(liso,float2((u).x,1.-(u).y),0)

// A cor que vai para a janela. O WPF deixa transparente a cor exata #0D0B0C, em qualquer janela: ela vira #0D0C0C.
float4 naTela(float3 c){c=round(saturate(c)*255.);if(all(c==float3(13.,11.,12.)))c.g=12.;return float4(c/255.,1.);}
