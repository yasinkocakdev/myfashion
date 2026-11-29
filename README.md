# myfashion

Kıyafet fotoğraflarından **stil profili** çıkaran, bunu alışveriş listesi ve kombin önerilerine dönüştüren, kendi bilgisayarında çalışan bir C# uygulaması.

> **Durum: Aktif geliştirme.** İlk çalışan sürüm (MVP) `improve/mvp` dalında inşa ediliyor.

## Hangi problemi çözüyor?

Beğendiğin bir tarzı (bir hesabın paylaşımlarını, kaydettiğin fotoğrafları) incelemek için yüzlerce fotoğrafa tek tek bakmak gerekir. myfashion bu fotoğrafları analiz eder ve şunları çıkarır:

- **Stil profili:** Renk paleti, en sık giyilen parçalar, görünen markalar, tekrar eden kombin formülleri.
- **Alışveriş listesi:** Bu tarzı yakalamak için alınabilecek parçalar.
- **Kombin önerileri.**

## İlkeler

- **Lokal ve ücretsiz:** Analiz varsayılan olarak bilgisayarındaki bir yapay zekâ modeliyle (Ollama) yapılır. Fotoğrafların hiçbir yere gönderilmez.
- **İsteğe bağlı yüksek kalite modu:** İstersen kendi API anahtarını girip daha güçlü bir model kullanabilirsin.
- **Sadece kıyafet:** Yüz tanıma, kimlik ya da konum bilgisi yok.
- **Kurulumsuz:** Hedef, çift tıklayınca açılan bir program.

## Teknoloji

.NET 10 · C# 14 · Blazor · EF Core + SQLite · Ollama · xUnit · GitHub Actions

## Yol haritası

- [x] Fikir ve tasarım ([docs/tasarim.md](docs/tasarim.md))
- [ ] 1. ay: Konsol uygulaması, elle yazılmış veriden stil istatistiği
- [ ] 2. ay: Çekirdek kütüphane, modeller, testler
- [ ] 3. ay: Lokal yapay zekâyla gerçek fotoğraf analizi
- [ ] 4. ay: Sürükle bırak arayüz ve rapor ekranı
- [ ] 5. ay: Yüksek kalite modu ve güvenlik
- [ ] 6. ay: Windows ve macOS için indirilebilir sürüm

Uygulama planı: [docs/superpowers/plans/2026-11-27-myfashion-mvp.md](docs/superpowers/plans/2026-11-27-myfashion-mvp.md)

## Nasıl çalıştırılır?

Ayrıntılı, adım adım kurulum rehberi hazırlanıyor. Kısaca: .NET 10 SDK, `ffmpeg` ve Ollama kurulu olmalı, sonra:

```bash
dotnet run --project src/MyFashion.Web
```

Uygulama `http://127.0.0.1:5080` adresinde açılır ve yalnızca bu bilgisayardan erişilebilir.

## Yapılandırma ve gizli bilgiler

- Ayarların hepsi `src/MyFashion.Web/appsettings.json` dosyasındadır ve hiçbiri gizli değildir. Her ayar ortam değişkeniyle değiştirilebilir. Hangi değişkenlerin olduğu, sahte değerlerle, [.env.example](.env.example) dosyasında yazar. Kendi değerlerini `.env` dosyasına yaz; `.env` git'e girmez.
- **Gizli bilgiler repoya hiç girmez.** Instagram erişim anahtarı uygulamanın Ayarlar sayfasından girilir ve veri klasöründe şifrelenmiş olarak saklanır (`secrets/instagram.dat`, yalnızca senin kullanıcın okuyabilir).
- Fotoğraflar, veritabanı ve analiz çıktıları da repo dışında, veri klasöründe durur. Varsayılan konum macOS'te `~/Library/Application Support/MyFashion`.
- Bir test (`SettingsFilesTests`), ayar dosyalarına yanlışlıkla bir anahtar ya da şifre yazılırsa build'i kırmızıya çevirir.

## Ne öğrendim?

Her ayın sonunda buraya kısa notlar eklenecek.
