# PassarIO

Programa para Windows que descobre qual música está tocando no PC, mesmo com gente falando por cima. Sem conta e sem chave. Desenvolvido por **La.BUILD**.

![PassarIO mostrando uma música encontrada, com a lista das anteriores ao lado](docs/screenshots/01-resultado.png)

*Todas as imagens deste repositório usam músicas, artistas e capas fictícios.*

## O que ele faz

- Escuta o **PC inteiro** ou, no Windows 11, **um programa só**.
- **Música com diálogo por cima:** separa a música da voz (modelo UVR-MDX-NET) e tenta de novo.
- Resultado com capa, artista, álbum e links para YouTube, YouTube Music, Spotify, Deezer e Apple Music.
- Ouvir um trecho de 30 s, favoritas e histórico com busca.
- Mini janela, bandeja e atalho global (padrão **Ctrl + Shift + O**).
- Três temas (Waves, Horizon e Minimum), em português e inglês.

## Reconhecimento

O reconhecimento é feito pelo **[ShazamIO](https://github.com/shazamio/ShazamIO)**, um projeto de terceiros (licença MIT) que o PassarIO instala e usa sem conta nem chave. É uma biblioteca **não oficial** do Shazam: o PassarIO não tem vínculo com o Shazam nem com a Apple, e o serviço pode limitar consultas, mudar ou parar de funcionar.

## Requisitos

- Windows 10 ou 11 de 64 bits. Escutar um programa só exige Windows 11 (build 20348 ou mais nova).
- Internet. Na primeira vez são baixados o Python portátil com o ShazamIO e, se houver diálogo, o modelo de 66 MB.

## Instalação

1. Baixe `PassarIO_0.7.0_win-x64.zip` na página de **Releases** e confira com o `SHA256SUMS.txt`:

   ```powershell
   Get-FileHash .\PassarIO_0.7.0_win-x64.zip -Algorithm SHA256
   ```

2. Extraia a pasta inteira e abra `PassarIO.exe`, mantendo a pasta `ShazamIO` ao lado.
3. **O programa não tem assinatura digital.** O Windows pode mostrar "O Windows protegeu o computador". Só use **Mais informações → Executar assim mesmo** se confiar na origem do arquivo.
4. Aceite a instalação do ShazamIO quando o PassarIO oferecer. O Python fica em `%LOCALAPPDATA%\Passarinho` e não altera o que já existe no Windows.

**Desinstalar:** feche o programa, apague a pasta extraída e, para remover tudo, as pastas listadas em [PRIVACY.md](PRIVACY.md). Se ligou "Iniciar com o Windows", desligue antes.

## Compilar

Precisa do .NET 8 SDK. O `compilar.cmd` instala pelo winget se faltar, gera `Programa-PassarIO\PassarIO.exe` e monta o `PassarIO.zip`.

```powershell
.\compilar.cmd
```

Testes do núcleo e da ponte com o ShazamIO (a segunda precisa de Python):

```powershell
dotnet run --project tests/Passarinho.Tests
```

```powershell
python tests/ShazamIO/test_bridge.py
```

As imagens são geradas pelo próprio app, com dados fictícios e uma pasta de dados separada. `-Parte` aceita `estreita`, `larga`, `mini`, `apresentacao` e `uso` (este último mexe no volume do app e toca trechos).

```powershell
.\tests\Retrato\retratar.ps1 -Tema Waves -Parte larga
```

### Organização

O código usa o nome interno **Passarinho**.

| Caminho | Conteúdo |
| --- | --- |
| `src\Passarinho.Core` | reconhecimento, links, capas, separação de áudio, configurações |
| `src\Passarinho.App` | interface WPF, captura de áudio, bandeja, atalhos |
| `src\Passarinho.App\Cena` | os três temas, em Direct3D 11 |
| `src\Passarinho.App\ShazamIO` | ponte Python e instalador |
| `tests` | testes e gerador de imagens |

## Limitações conhecidas

- Não escolhe uma aba do navegador: o navegador aparece como um programa só.
- Na janela larga, algumas telas (erro no Waves, separando e título longo no Minimum) deixam poucos pontos transparentes entre o texto e a cena.
- O reconhecimento depende de um serviço de terceiros, sem garantia.

## Capturas

| | |
| --- | --- |
| ![Tela inicial em espera](docs/screenshots/02-inicio.png) | ![Escutando](docs/screenshots/03-escutando.png) |
| ![Tema Horizon](docs/screenshots/05-horizon.png) | ![Tema Minimum](docs/screenshots/06-minimum.png) |
| ![Configurações](docs/screenshots/07-configuracoes.png) | ![Lista de músicas encontradas](docs/screenshots/04-encontradas.png) |
| ![Escolha da fonte](docs/screenshots/08-fonte.png) | ![Mini janela com o resultado](docs/screenshots/09-mini.png) |

## In English

PassarIO is a Windows app that identifies the song playing on your PC, even with people talking over it. No account or API key. It uses [ShazamIO](https://github.com/shazamio/ShazamIO), an unofficial Shazam library. The interface is available in English.

## Contribuir

Veja [CONTRIBUTING.md](CONTRIBUTING.md). Alterações em [CHANGELOG.md](CHANGELOG.md).

## Créditos e licença

Copyright © 2026 La.BUILD. Software livre sob a [GNU GPL v3.0 apenas](LICENSE) (`GPL-3.0-only`), com uma [permissão adicional para o DirectML](LICENSE-EXCEPTION.md), sem qualquer garantia.

Componentes de terceiros mantêm as suas licenças: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
