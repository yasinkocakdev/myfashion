# Opus stilist ve "Benim stilim": tasarım

Tarih: 29 Kasım 2026 · Dal: `improve/mvp` · Durum: onay bekliyor

## Amaç ve neden

myfashion bugün başka hesapların stilini yerel bir modelle (Qwen) çıkarıyor ve öneriler üretiyor. Kullanıcı iki şey istiyor:

1. **Düşünen ve karar veren taraf Claude Opus 5.5 olsun.** Kombin kuralları, ne alınmalı, ne iyi ne kötü gibi yargılar daha güçlü bir modelden gelsin.
2. **Kişi kendi fotoğraflarını yüklesin** ve şu cevapları alsın: kendisinde ne iyi duruyor, ne kötü, ne almalı. Bu değerlendirme yeni fotoğraf geldikçe güncellensin.

Hedef, kullanıcının bir hesabın "kopyası" olması değil: "Kıyafet işinde gözü olmayan birine göz olmak", yani o kalitede, kişiye uyan bir stil kurmak.

Proje GitHub'da açık. Başkaları da kendi bilgisayarında çalıştıracak ve ileride uygulama yerel olmaktan çıkabilir. Bu yüzden tasarım tek kullanıcıya kilitlenmemeli, Anthropic anahtarı olmayan biri de uygulamayı kullanabilmeli.

## Hedefler

- Kullanıcının kendi fotoğraflarını tarayıcıdan yükleyebilmesi (ayna, kombin fotoğrafı).
- Opus'un bu fotoğraflara doğrudan bakıp şunları üretmesi:
  - **İyi gidenler:** neyin işe yaradığı ve nedeni.
  - **Düzeltilecekler:** sorun, neden sorun olduğu ve yapılacak somut düzeltme.
  - **Dolabın:** fotoğraflarda görülen ve kullanıcıda olan parçalar.
  - **Al:** öncelik sırasıyla eksik parçalar. Dolapta olan tekrar önerilmez. Marka yalnızca izinli katalogdan gelir, linkleri kod üretir.
  - **Kombinler:** dolaptaki parçalarla ve alınacaklarla.
- Değerlendirmenin bir **referans hesaba** (ör. beğendiğin bir hesap) göre yapılması. Referans seçilmezse genel stil kurallarına göre.
- **Güncellenme:** Her değerlendirme tarihiyle saklanır. Yeni fotoğraf eklenince yeni değerlendirme önceki değerlendirmeyi de görür ve "geçen sefere göre" bölümü yazar (ne düzelmiş, ne hâlâ sorun). Dolap fotoğraflar arttıkça birikir.
- Mevcut "Stil rehberi" (başka hesaplar için öneriler) Opus ile üretilir: Qwen'in profil özeti, marka bilgisi ve en fazla 12 örnek fotoğraf kullanılır.
- **Anahtar yoksa** her şey bugünkü gibi yerel modelle çalışır. "Benim stilim" ise yerel modelle sınırlı bir sürüm sunar: dolap çıkarımı ve kural tabanlı öneriler; iyi/kötü yorumu "Opus anahtarı gerekli" der.

## Hedef dışı (şimdilik)

- Kullanıcı hesapları, giriş, sunucuda çalışma. Kod buna engel olmayacak şekilde yazılır, kendisi kurulmaz.
- Opus'un webde ürün araması (`web_search`). Gerçek ürün linkleri ileride ayrı bir adım olabilir. Şimdilik linkleri yine kod, izinli mağazalardan üretir.
- Başka hesapların bütün fotoğraflarını Opus'a göndermek (kullanıcı hibrit modeli seçti).
- Vücut hakkında yorum.

## Kaçınılacaklar (başarısızlık sayılır)

- Kişinin vücudu, kilosu ya da görünüşü hakkında yorum. Yorumlar yalnızca kıyafet hakkında olur: kesim, boy, oran, renk, uyum, bakım.
- "Şu hesabı kopyala" tonu, yalakalık ya da boş övgü.
- Fotoğrafın kullanıcının haberi olmadan bilgisayardan çıkması. Opus'a giden her istek, arayüzde ne gideceğini söyleyen bir onay düğmesiyle başlar.
- Anahtarın loga, tarayıcıya ya da git'e düşmesi.
- Modelin uydurduğu bir linkin ya da markanın kullanıcıya gösterilmesi.

## Kısıtlar

- .NET 10, mevcut katmanlar (Core / Infrastructure / Web), TreatWarningsAsErrors, testler yeşil.
- **Yeni kütüphane:** resmi `Anthropic` NuGet paketi. Kullanıcının kuralı gereği onay ister. Bu tasarımın onayı bu paketin eklenmesini de kapsar.
- **Şema değişikliği:** yeni tablolar (aşağıda). Bu tasarımın onayı bu değişikliği de kapsar.
- Model: `claude-opus-5-5`. Düşünme her zaman açık (adaptive), `effort` açıkça `high` verilir. Cevap `output_config.format` ile JSON şemasına bağlanır. Reddedilen istekler için sunucu tarafı yedek (`fallbacks: "default"`) açık olur; `stop_reason` her seferinde kontrol edilir.
- Maliyet yaklaşık şu şekildedir:
  - Opus 5.5: girdi için milyon token başına $4, çıktı için $20.
  - 768 px'lik bir fotoğraf yaklaşık 800 token tutar, yani fotoğraf başına yaklaşık 0,3 cent.
  - Bir "Benim stilim" değerlendirmesi (en fazla 12 kendi fotoğrafı + en fazla 6 referans fotoğrafı + özet) yaklaşık 5–10 cent tutar.
  - Arayüz her çağrıdan sonra gerçek token kullanımını ve tahmini maliyeti gösterir.

## Yaklaşımlar

1. **Kod toplar, Opus bir çağrıda karar verir (seçilen).** Kod profili, markaları, dolabı, önceki değerlendirmeyi ve fotoğrafları hazırlar. Opus yapılandırılmış JSON döner. Parser katalog ve izin listeleriyle doğrular. Ucuz, tekrarlanabilir, sahte HTTP ile test edilebilir. Mevcut `IRecommendationGenerator` deseniyle aynı.
2. **Araç kullanan ajan.** Opus araçlarla veriyi kendisi ister. Daha esnek ama 3–10 kat pahalı ve yavaş, test etmesi zor. Bu iş tek seferlik bir değerlendirme olduğu için gereksiz.
3. **Opus sadece metni güzelleştirir.** Kararları yerel model verir. Kullanıcının istediği "karar veren Opus" rolünü karşılamıyor.

Kullanıcı nasıl yapılacağını bana bıraktı; 1. yaklaşım seçildi.

## Tasarım

### Katmanlar

- **Core**
  - `Wardrobe/`: `WardrobePhoto`, `WardrobeItem`, `StyleReview` (İyi gidenler, Düzeltilecekler, Dolap, Al, Kombinler, "Geçen sefere göre", Kullanım).
  - `IStyleReviewer` arayüzü.
  - `StyleReviewParser`: sıkı JSON doğrulama, uzunluk sınırları, katalog dışı markayı atar, linkleri `StoreCatalog` ile kod üretir.
  - `ReviewPromptWriter`: profil, dolap ve önceki değerlendirmenin metin özeti.
- **Infrastructure**
  - `Claude/ClaudeOptions`: Model (varsayılan `claude-opus-5-5`), Effort, MaxTokens, en çok kaç fotoğraf.
  - `Claude/ClaudeStyleReviewer : IStyleReviewer`.
  - `Claude/ClaudeRecommendationGenerator : IRecommendationGenerator`: mevcut Ollama üreticisinin Opus karşılığı; aynı izinli marka listesini kullanır.
  - Fotoğraflar küçültülmüş JPEG olarak base64 gönderilir; bunlar mevcut ffmpeg hazırlığından gelir.
  - EF varlıkları ve migration `AddWardrobe`:
    - `WardrobePhotos`: yol, hash, yükleme tarihi.
    - `StyleReviews`: tarih, referans hesap, model, token kullanımı, JSON sonuç.
- **Web**
  - `ClaudeKeyStore`: `InstagramCredentialStore` ile aynı yöntem; Data Protection, dosya `600`, klasör `700`. Anahtar tarayıcıya geri gönderilmez.
  - Ayarlar sayfasında "Claude (Opus) bağlantısı" bölümü: anahtar, "Test et" düğmesi, durum. Anahtar ortam değişkeninden de okunur (`ANTHROPIC_API_KEY`).
  - Yeni sayfa `/me` ("Benim stilim"):
    - yükleme alanı (`InputFile`, yalnızca JPEG/PNG, HEIC ise kurulu ffmpeg çözebiliyorsa, dosya başına 15 MB, seferde en fazla 20 dosya),
    - referans hesap seçimi,
    - "Opus ile değerlendir" düğmesi ve yanında "X fotoğraf Anthropic'e gönderilecek" notu,
    - sonuç ve geçmiş değerlendirmeler listesi.
  - Hesap sayfasında "Stil rehberini oluştur" düğmesi: anahtar varsa Opus, yoksa Qwen kullanılır. Hangisinin kullanıldığı yazar.
- **DI:** `IRecommendationGenerator` anahtar varsa Claude, yoksa Ollama üreticisine çözülür. Seçim istek anında yapılır; anahtar eklenince uygulamayı yeniden başlatmak gerekmez.

### Akış: "Benim stilim" değerlendirmesi

1. Kullanıcı fotoğraf yükler. Fotoğraflar `DataRoot/me/photos/` klasörüne kaydedilir; aynı hash'e sahip fotoğraf atlanır. Yerel model fotoğrafları tarar ve parçaları dolaba ekler. Bu adım ücretsizdir, fotoğraflar dışarı çıkmaz.
2. Kullanıcı "Opus ile değerlendir" düğmesine basar. Kod şunları toplar:
   - en yeni 12 kendi fotoğrafı,
   - referans hesabın profil özeti ve moodboard'dan 6 fotoğraf,
   - dolap,
   - tercihler (bütçe, beden),
   - önceki değerlendirmenin özeti,
   - izinli marka listesi.
3. Opus JSON döner. Parser doğrular ve sonuç `StyleReviews` tablosuna kaydedilir. Token kullanımı da saklanır.
4. Sayfa sonucu gösterir. Geçmiş değerlendirmeler tarihleriyle listelenir.

### Güvenlik ve gizlilik

- Anahtar yalnızca sunucu tarafında kullanılır ve loglanmaz. `ToString` anahtarı gizler.
- Yüklenen dosya önce uzantı ve "magic bytes" ile doğrulanır, sonra ffmpeg ile yeniden JPEG'e çevrilir. EXIF (konum bilgisi dahil) bu dönüşümde silinir. Dosya adı kullanıcıdan alınmaz, hash'ten üretilir.
- Prompt injection: fotoğraftaki yazılar ve açıklamalar veridir. Sistem istemi bunu söyler ve şema yalnızca beklenen alanlara izin verir. Linkleri kod üretir.
- Hata mesajlarında anahtar ya da iç yol görünmez. 401 hatası "anahtar geçersiz", 429 hatası "kota/hız sınırı" olarak gösterilir.
- Başka hesapların fotoğrafları için de onay düğmesi gerekir: "Stil rehberi Opus ile oluşturulursa 12 örnek fotoğraf gönderilir".

### Testler

- Parser: geçersiz JSON, katalog dışı marka, uydurma link, uzunluk sınırı, boş bölümler.
- `ClaudeStyleReviewer`: sahte `HttpMessageHandler` ile istek gövdesi (model, effort, şema, fotoğraf sayısı, base64), `refusal` ve `max_tokens` durma sebepleri, 401/429 eşlemesi. SDK'nın `HttpClient` desteği uygulama sırasında doğrulanır. Desteklemiyorsa testler arayüzün sahte bir uygulamasıyla yapılır.
- Anahtar deposu: şifreli yazma, bozuk dosya, temizleme.
- Yükleme: yanlış tür, fazla büyük, aynı fotoğraf iki kez, EXIF'in silinmesi.
- bUnit: `/me` sayfasının yükleniyor/boş/hata durumları, "anahtar yok" durumu, onay notu.
- Gerçek Opus ile bir uçtan uca deneme (kullanıcının anahtarıyla, birkaç cent).

### Commit sırası (her biri build ve testler yeşilken)

1. `feat(claude)`: SDK, seçenekler, anahtar deposu, ayarlar bölümü ve bağlantı testi.
2. `feat(recommendations)`: Opus stil rehberi üreticisi ve anahtar yoksa Qwen'e dönüş.
3. `feat(wardrobe)`: yükleme, dolap tabloları, migration, yerel tarama.
4. `feat(review)`: Opus değerlendirmesi, parser, geçmiş.
5. `feat(ui)`: `/me` sayfası.
6. `docs`: README'de Claude anahtarı adımı ve LEARNING.md notları.

## Kullanıcının verdiği kararlar

- Hibrit model: Başka hesapları yerel model tarar, Opus özeti ve en fazla 12 örnek fotoğrafı görür. Kullanıcının kendi fotoğraflarına doğrudan bakar.
- "Daha iyisini sen yaparsın": Nasıl yapılacağı bana bırakıldı.
- Proje açık kaynak ve başkaları da kullanacak.

## Benim kararlarım (kullanıcı kontrol etsin)

- Effort `high`; ayarlardan değiştirilebilir.
- Kendi fotoğrafı için tek seferde en fazla 12, referans için 6 fotoğraf.
- "Güncellenme" yorumum: tarihli değerlendirme geçmişi, birikmeli dolap ve "geçen sefere göre" bölümü.
- Anahtar yoksa yerel modele geri dönüş.
- Opus'a giden her istekten önce onay düğmesi.
- Web'de ürün araması şimdilik yok.

## Uygulayıcıya kalanlar

- Sistem isteminin son metni (Türkçe çıktı, ton kuralları yukarıda).
- Arayüz yerleşiminin ayrıntıları (mevcut token'lar ve bileşenlerle).
- SDK tipleri: derleyici hatalarına göre bulunur.
