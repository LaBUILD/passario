// Um triangulo que cobre a tela inteira, no sentido do relógio (o outro lado é descartado).
float4 main(uint i : SV_VertexID) : SV_Position { return float4(i == 2 ? 3. : -1., i == 1 ? 3. : -1., 0., 1.); }
