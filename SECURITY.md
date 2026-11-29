# Güvenlik

## Açık bildirmek

Bir güvenlik açığı bulduysan lütfen **herkese açık bir issue açma**.
Repodaki **Security → Report a vulnerability** düğmesini kullan
(doğrudan link: https://github.com/yasinkocakdev/myfashion/security/advisories/new).
Bu bildirim yalnızca proje sahibine görünür.

Şunları yazman yeterli:

- Açığın ne olduğu ve nerede olduğu (sayfa, dosya ya da uç nokta).
- Nasıl tekrar edileceği.
- Olası etkisi.

Bildirimde gerçek erişim anahtarı, şifre ya da başkasına ait kişisel veri paylaşma.

## Kapsam

myfashion kendi bilgisayarında çalışan, tek kullanıcılı bir uygulamadır. Varsayılan olarak yalnızca `127.0.0.1` adresinde dinler.
Yapılmış güvenlik denetimi ve bilinen kalan riskler: [docs/security-review.md](docs/security-review.md).

## Desteklenen sürüm

Yalnızca `main` dalının son hâli desteklenir.
