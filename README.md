<img src="docs/images/cover.png" alt="A sewn-in clothing label that says myfashion: outfit photos in, style profile out, 100% your own computer. Five fabric swatches next to it" width="100%">

# myfashion

[![CI](https://github.com/yasinkocakdev/myfashion/actions/workflows/ci.yml/badge.svg)](https://github.com/yasinkocakdev/myfashion/actions/workflows/ci.yml)

A C# app that looks at outfit photos and turns them into a **style profile**, a shopping list and outfit ideas. The AI model runs on your own computer.

> **Status: test version.** It works; if something breaks, [tell me](#report-a-bug). The interface is in Turkish. · [Türkçe README](README.tr.md)

## What problem does it solve?

To understand a style you like, you would have to look at hundreds of photos one by one. myfashion does that and gives you:

- **A style profile:** color palette, most worn pieces, visible brands, repeating outfit formulas.
- **A shopping list:** pieces that get you closer to that style.
- **Outfit ideas** from those pieces.

## Principles

- **Local and free.** Photos are analyzed by a model on your machine ([Ollama](https://ollama.com)). Your photos are not sent anywhere unless you add a Claude key or run the `/stil-degerlendir` command. Only brand names are looked up online (Wikidata); set `Brands:OnlineResearch` to `false` to turn that off.
- **Better quality is a choice.** With your own API key, a stronger model (Claude Opus) can write the style guide and review your outfits. You see how many photos will be sent before you press the button.
- **Clothes only.** No face recognition, no identity, no location.

## Built with

.NET 10 · C# 14 · Blazor · EF Core + SQLite · Ollama · xUnit · GitHub Actions

| Project | Job |
|---|---|
| `src/MyFashion.Core` | The rules: style statistics, brands, wardrobe. No database or web code |
| `src/MyFashion.Infrastructure` | Database, Ollama, Claude, Instagram API, ffmpeg |
| `src/MyFashion.Web` | The Blazor interface |

## Run it

You only need [Docker](https://www.docker.com/products/docker-desktop/):

```bash
git clone https://github.com/yasinkocakdev/myfashion.git
cd myfashion
docker compose up
```

Open **http://localhost:5080**. The first start downloads the vision model once (about 6 GB). The app is reachable only from your own computer.

<details>
<summary><b>On a Mac: make it faster</b></summary>

Docker can't use the Mac's graphics chip, so the model is very slow inside it. Install Ollama on the Mac and connect the app to it:

```bash
brew install ollama && brew services start ollama
ollama pull qwen3-vl:8b-instruct
OLLAMA_BASE_URL=http://host.docker.internal:11434 docker compose up app --no-deps
```

</details>

<details>
<summary><b>With .NET, to change the code</b></summary>

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download), `ffmpeg` and [Ollama](https://ollama.com).

```bash
brew install ffmpeg ollama && brew services start ollama
ollama pull qwen3-vl:8b-instruct
dotnet run --project src/MyFashion.Web -- --Ollama:VisionModel=qwen3-vl:8b-instruct
```

Tests: `dotnet test --solution MyFashion.slnx`

</details>

### Your first analysis

1. Put screenshots or screen recordings in a folder. With Docker: `inbox/<account-name>/`, and type `/inbox/<account-name>` in the app.
2. Enter the account name and the folder on the home page and press **Analizi başlat** (start).
3. The account page shows the profile, the brands and the outfit formulas. **Stil rehberini oluştur** adds the shopping list and the outfits.

The optional parts (your own wardrobe, Claude Opus and its cost, the Instagram API) and troubleshooting are in the [Turkish README](README.tr.md).

## Your data

- Photos, the database and results stay in a data folder outside this repository.
- API keys are entered in the app's settings and saved encrypted. A test turns the build red if a key ever lands in a settings file.
- The security review and its known remaining risks: [docs/security-review.md](docs/security-review.md) (Turkish).

## Not done yet

- A download you can open with a double click, for Windows and macOS.
- Adding photos by drag and drop.

## Report a bug

[Open an issue](https://github.com/yasinkocakdev/myfashion/issues/new/choose). Hide access keys and other people's photos in screenshots and logs. For a security problem, use the private way in [SECURITY.md](SECURITY.md).
