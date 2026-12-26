# Privacidade

O PassarIO não tem conta, servidor próprio, anúncios, telemetria própria nem atualizador automático.

**O áudio** é capturado do som do PC (não do microfone) só enquanto você manda escutar. A impressão digital de trechos de até 12 segundos é calculada no computador pelo [ShazamIO](https://github.com/shazamio/ShazamIO) e enviada ao Shazam. Os arquivos WAV temporários são apagados ao terminar.

**Outras conexões:**

| Destino | O que vai | Quando |
| --- | --- | --- |
| Shazam (via ShazamIO) | impressão digital do áudio | ao escutar |
| iTunes (Apple) e Deezer | nome da música e do artista | capa e trecho de 30 s |
| YouTube | nome da música e do artista | procurar o clipe |
| GitHub | download do modelo de separação | primeira vez que for preciso |
| python.org, pypa.io, PyPI | download do Python e do ShazamIO | instalar ou reparar |

Como em qualquer conexão, esses serviços veem o seu endereço IP e seguem as próprias políticas. Componentes da Microsoft usados pelo programa (.NET, DirectML) também têm termos próprios.

**O que fica no computador**, sem cifragem:

- `%APPDATA%\PassarIO`: configurações, histórico e registro de erros (`erro.txt`, também criado ao lado do programa).
- `%LOCALAPPDATA%\Passarinho`: Python portátil, ShazamIO e o modelo de separação.

Para apagar tudo, exclua essas pastas. Confira o `erro.txt` antes de anexar a uma issue: ele pode conter caminhos com o seu nome de usuário.
