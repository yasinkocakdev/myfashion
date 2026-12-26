# myfashion

[English](README.md)

Kıyafet fotoğraflarından **stil profili** çıkaran, bunu alışveriş listesi ve kombin önerilerine dönüştüren, kendi bilgisayarında çalışan bir C# uygulaması.

> **Durum: Test sürümü.** Çalışıyor, deneyip [hata bildirebilirsin](#hata-bildirmek).

## Hangi problemi çözüyor?

Beğendiğin bir tarzı (bir hesabın paylaşımlarını, kaydettiğin fotoğrafları) incelemek için yüzlerce fotoğrafa tek tek bakmak gerekir. myfashion bu fotoğrafları analiz eder ve şunları çıkarır:

- **Stil profili:** Renk paleti, en sık giyilen parçalar, görünen markalar, tekrar eden kombin formülleri.
- **Alışveriş listesi:** Bu tarzı yakalamak için alınabilecek parçalar.
- **Kombin önerileri.**

## İlkeler

- **Lokal ve ücretsiz:** Analiz varsayılan olarak bilgisayarındaki bir yapay zekâ modeliyle (Ollama) yapılır. Claude anahtarı eklemediğin ve `/stil-degerlendir` kullanmadığın sürece fotoğrafların hiçbir yere gönderilmez.
- **İsteğe bağlı yüksek kalite modu:** İstersen kendi API anahtarını girip stil rehberini ve kombin değerlendirmeni daha güçlü bir modele (Claude Opus) yaptırabilirsin. Fotoğraf taraması yine yerel modelde kalır.
- **Sadece kıyafet:** Yüz tanıma, kimlik ya da konum bilgisi yok.
- **Kurulumsuz:** Hedef, çift tıklayınca açılan bir program. Henüz yok: şimdilik Docker ya da .NET ile çalıştırılır.

## Teknoloji

.NET 10 · C# 14 · Blazor · EF Core + SQLite · Ollama · xUnit · GitHub Actions

## Yol haritası

Başta aylık bir plan vardı; sonra uygulama tek seferde yapıldı ([docs/tasarim.md](docs/tasarim.md), v3). İşaretler kodun bugünkü hâlini gösterir.

- [x] Fikir ve tasarım ([docs/tasarim.md](docs/tasarim.md))
- [x] 1. ay: Stil istatistiği (renkler, parçalar, markalar, kombin formülleri)
- [ ] 1. ay: Elle yazılmış veriyle çalışan ayrı bir konsol uygulaması (yapılmadı; istatistik doğrudan web uygulamasında)
- [x] 2. ay: Çekirdek kütüphane, modeller, testler
- [x] 3. ay: Lokal yapay zekâyla gerçek fotoğraf analizi
- [x] 4. ay: Web arayüzü ve rapor ekranı
- [ ] 4. ay: Sürükle bırak ile fotoğraf ekleme (şimdilik klasör yolu ya da **Fotoğraf seç** düğmesi)
- [x] 5. ay: Yüksek kalite modu (Claude Opus; testlerde gerçek API çağrılmaz) ve güvenlik denetimi ([docs/security-review.md](docs/security-review.md))
- [ ] 6. ay: Windows ve macOS için indirilebilir sürüm

Uygulama planı: [docs/superpowers/plans/2026-11-27-myfashion-mvp.md](docs/superpowers/plans/2026-11-27-myfashion-mvp.md)

## Nasıl çalıştırılır?

### Yol 1: Docker ile tek komut (önerilen)

Gereken tek şey [Docker Desktop](https://www.docker.com/products/docker-desktop/) (ya da Linux'ta Docker Engine + Compose).

```bash
git clone https://github.com/yasinkocakdev/myfashion.git
```

```bash
cd myfashion
```

```bash
docker compose up
```

Sonra tarayıcıda **http://localhost:5080** adresini aç.

- İlk açılışta görsel model (yaklaşık 6 GB) bir kez indirilir. Hızlı bir bağlantıda 5–10 dakika sürer, sonraki açılışlarda beklemez.
- Uygulama yalnızca bu bilgisayardan erişilebilir (`127.0.0.1`). Veriler Docker'ın `myfashion-data` biriminde kalır.
- Durdurmak için `Ctrl+C`, arka planda çalıştırmak için `docker compose up -d`.

**macOS'te hız için:** Docker, Mac'in grafik işlemcisini kullanamadığı için model Docker içinde çok yavaş çalışır. Ollama'yı Mac'e kur ve uygulamayı ona bağla:

```bash
brew install ollama && brew services start ollama
```

```bash
ollama pull qwen3-vl:8b-instruct
```

```bash
OLLAMA_BASE_URL=http://host.docker.internal:11434 docker compose up app --no-deps
```

### Yol 2: .NET ile (geliştirmek isteyenler için)

Gerekenler: [.NET 10 SDK](https://dotnet.microsoft.com/download), `ffmpeg` ve [Ollama](https://ollama.com).

```bash
brew install ffmpeg ollama && brew services start ollama
```

```bash
ollama pull qwen3-vl:8b-instruct
```

```bash
dotnet run --project src/MyFashion.Web -- --Ollama:VisionModel=qwen3-vl:8b-instruct
```

Uygulama `http://127.0.0.1:5080` adresinde açılır. Testleri çalıştırmak için `dotnet test --solution MyFashion.slnx`.

### İlk analiz

1. Bir hesabın paylaşımlarının ekran görüntülerini ve öne çıkan hikâyelerin ekran kayıtlarını bir klasöre koy.
   - Docker kullanıyorsan: `inbox/<hesap-adı>/` klasörüne koy, uygulamada klasör olarak `/inbox/<hesap-adı>` yaz.
   - .NET ile çalıştırıyorsan: bilgisayarındaki klasörün tam yolunu yaz.
2. Ana sayfada hesap adını ve klasörü girip **Analizi başlat**'a bas. İlerleme canlı görünür.
3. Bitince hesap sayfasında stil profili, marka kartları ve kombin formülleri çıkar. Aynı sayfadaki **Stil rehberini oluştur** düğmesi alışveriş listesini ve kombinleri hazırlar.

İsteğe bağlı: Kendi İşletme/İçerik Üreticisi hesabın varsa post ve reels'leri Instagram'ın resmi API'siyle de çekebilirsin: [docs/instagram-api-kurulum.md](docs/instagram-api-kurulum.md).

### Benim stilim ve Claude Opus (isteğe bağlı)

**Benim stilim** sayfasına kendi kombin fotoğraflarını ekle. Yerel model dolabını çıkarır; bu adımda hiçbir şey internete gitmez.

**Claude aboneliğin varsa (ücretsiz yol):** Claude Code'da bu projeyi aç ve `/stil-degerlendir` yaz; istersen "@hesapadı'na göre" diye beğendiğin bir referans hesabı ekle. Opus fotoğraflarına bakar, iyi gidenleri, düzeltilecekleri, dolabını, alınacakları ve kombinleri yazar; değerlendirme **Benim stilim** sayfasında geçmişiyle birlikte görünür. Ek ücret yok, aboneliğinin kullanım hakkından düşer. Okunan fotoğraflar sohbetin parçası olarak Anthropic'e gider. Bu yol için uygulamayı .NET ile çalıştırman gerekir (Yol 2): komut, Docker biriminin içindeki verilere ulaşamaz.

**Ücretli API anahtarın varsa:** değerlendirmeyi ve stil rehberini doğrudan uygulamanın içinden de Claude Opus 5.5 ile yaptırabilirsin:

1. https://console.anthropic.com/settings/keys adresinden bir API anahtarı al. Kullanım ücretlidir ve Claude aboneliğinden ayrıdır.
2. Uygulamada **Ayarlar → Claude (Opus) bağlantısı** bölümüne yapıştır ve **Kaydet ve test et**'e bas.
3. **Benim stilim** sayfasında istersen bir referans hesap seç ve **Opus ile değerlendir**'e bas. Gönder demeden önce kaç fotoğrafın Anthropic'e gideceği yazar.

Ne gider, ne kadar tutar?
- Yalnızca sen düğmeye bastığında; değerlendirmede en fazla 12 kendi fotoğrafın ve referans hesaptan 6 fotoğraf, stil rehberinde en fazla 12 örnek fotoğraf. Fotoğraflar küçültülür ve konum gibi bilgiler silinir.
- Değerlendirmede ayrıca **Gönder** onayı istenir. Stil rehberinde ikinci bir onay yoktur: kaç fotoğrafın gideceği düğmenin yanında yazar.
- Bir değerlendirmenin yaklaşık 5–10 cent tutması beklenir (tahmin). Kullanılan token sayısından hesaplanan tutar sonucun üstünde yazar.
- Anahtar yoksa stil rehberi yerel modelle hazırlanır ve hiçbir şey dışarı gönderilmez.

### Sorun giderme

| Belirti | Çözüm |
|---|---|
| "Ollama çalışmıyor" uyarısı | Docker'da `ollama-pull` bitene kadar bekle. Mac'te `brew services start ollama`. |
| Analiz çok yavaş | Mac'te Docker yerine Mac'e kurulu Ollama kullan (yukarıda). İlk görsel modeli belleğe yüklediği için hep daha uzun sürer. |
| "Hiç dosya işlenmedi" | Klasör yolu yanlış ya da klasör boş. Docker'da yol `/inbox/...` ile başlamalı. |
| 5080 portu dolu | `compose.yaml` içindeki `127.0.0.1:5080:8080` satırında soldaki sayıyı değiştir. |

## Yapılandırma ve gizli bilgiler

- Ayarların hepsi `src/MyFashion.Web/appsettings.json` dosyasındadır ve hiçbiri gizli değildir. Her ayar ortam değişkeniyle değiştirilebilir. Sık kullanılanlar, sahte değerlerle, [.env.example](.env.example) dosyasında yazar.
  - `dotnet run` `.env` dosyasını **okumaz**; değişkeni terminalde ver. Örnek: `MyFashion__DataRoot=/tam/yol dotnet run --project src/MyFashion.Web -- --Ollama:VisionModel=qwen3-vl:8b-instruct`
  - Docker Compose `.env` dosyasından yalnızca `OLLAMA_BASE_URL` ve `OLLAMA_VISION_MODEL` değerlerini alır. `.env` git'e girmez.
- **Gizli bilgiler repoya hiç girmez.** Instagram erişim anahtarı ve Claude API anahtarı uygulamanın Ayarlar sayfasından girilir ve veri klasöründe şifrelenmiş olarak saklanır (`secrets/instagram.dat`, `secrets/claude.dat`; yalnızca senin kullanıcın okuyabilir).
- Fotoğraflar, veritabanı ve analiz çıktıları da repo dışında, veri klasöründe durur. Varsayılan konum macOS'te `~/Library/Application Support/MyFashion`.
- Bir test (`SettingsFilesTests`), ayar dosyalarına yanlışlıkla bir anahtar ya da şifre yazılırsa build'i kırmızıya çevirir.

## Hata bildirmek

Bir şey çalışmazsa [yeni bir issue aç](https://github.com/yasinkocakdev/myfashion/issues/new/choose) ve **Hata bildir** formunu doldur. Form; ne olduğunu, nasıl tekrar edileceğini ve uygulamayı nasıl çalıştırdığını sorar.
Ekran görüntüsü ya da log paylaşırken erişim anahtarlarını ve başkalarının fotoğraflarını gizle.
Güvenlik açığı bulduysan issue açma, [SECURITY.md](SECURITY.md)'deki gizli bildirim yolunu kullan.

## Ne öğrendim?

Projedeki önemli kararların notları [LEARNING.md](LEARNING.md) dosyasında. Aylık öğrenme notları henüz yazılmadı.
