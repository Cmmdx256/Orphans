# Granny Multiplayer Mod incelemesi

[English](REPO-REVIEW.md) · **Türkçe**

[İncelenen kaynak sürümü](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/tree/a0d76dd733bfdffec7d50fc89d3cef838890071d) için menü, lobi, ortak ayarlar, dünya ve izleyici kodunu okudum. Diğer modu çalıştırmadım. Orphans paketine o depodan kod veya varlık eklemedim.

## Orphans 0.9.1 karşılaştırması

[Referans modun kullanım kılavuzu](https://github.com/Qubovskyy/Granny-Multiplayer-Mod#how-to-play) ile karşılaştırma

| İşlev | Orphans 0.9.1 |
| --- | --- |
| Steam odası | Arkadaş lobileri ve herkese açık lobiler, şifre, kimlik, arkadaş seçimi, Steam bağlantısı ve oyun başlatma parametresi. Deneysel Steam P2P, oyunla gelen eski arayüzü kullanır. İki hesapla doğrulama bekliyor. |
| Doğrudan bağlantı | TCP 38641 (veya seçilen port), davet ve isteğe bağlı şifre. F5 etkin Radmin VPN, Hamachi, Tailscale ve ZeroTier IPv4 adresleri arasında geçiş yaptırır; manuel adres de desteklenir. Diğer modun UDP 27777 protokolüyle uyumlu değildir. |
| Ortak ayarlar | Hazır kontrolü, kurucunun menüsünü izleme, giriş sahnesini kurucunun atlaması, yerel duraklatma, görüş açısı kilidi, ilk veya son ölümde gün değişimi ve isteğe bağlı geç katılım. |
| İletişim | T yazılı sohbet, isteğe bağlı V bas konuş, mikrofon seçimi, ses düzeyi ve mesafe. Sürekli açık mikrofon, sesle etkinleştirme ve cihaz önizlemesi yok. |
| Görünüm | Oyuncu etiketleri, sekiz kıyafet rengi, yazı boyutu, çözünürlük ve ekran modu. Haricî model dosyaları ve model düzenleyici yok. |
| Oynanış | Yerel oyunun yönettiği ortak hayatta kalma. PvP rolü ve özel saklanma yeri kuralları eklenmedi. |
| Dil ve erişim | Türkçe ve İngilizce. T/V ve Y/X tuş çiftleri, yapılandırma dosyasında ayrı tuş seçimi. Lehçe arayüz yok. |

0.9.1 yalnızca güvenilen oyuncularla denenmelidir. Başka bir projenin hesap kimlikleri, yönetici ayrıcalıkları veya oyun varlıkları pakete eklenmez.

## Orphans 0.7.7 menüsüne yansıyan kararlar

- [Başlangıç ekranı](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/UI/LobbyUI.cs#L840-L849) kurma ve katılma seçeneklerini ayırıyor. Orphans ana ekranında da bu iki eylem öne çıkıyor. Adres, şifre ve bağlantı ayarları ilgili ekranda açılıyor.
- [Lobi koşulu](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Net/Session.cs#L590) kurucuyu hazır kabul ediyor. [Başlatma denetimi](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/GameFlow.cs#L392-L409) oyun başlamadan hazır durumunu yeniden kontrol ediyor. Orphans'ta hazır kontrolü zaten vardı. Konuk sayacı yalnızca yerel listeyi okuyordu. Artık konuklar kurucunun ilettiği oyuncu listesini görüyor. Hazırlığı geri almak Başlat seçeneğini yeniden gizliyor.
- [Bağlantı seçenekleri](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/README.md#how-to-play) farklı. Diğer modun doğrudan bağlantısı UDP kullanıyor. Orphans doğrudan bağlantıda TCP kullanıyor ve oda daveti istiyor. Aynı özel ağda bile iki modun davetleri birbirinin yerine kullanılamaz. Tailscale grubunda herkes aynı Orphans sürümünü kurmalı.

## Oyun içi karşılaştırma ve sonraki testler

- [Ortak ayarlar](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/MenuOptions.cs#L90-L122) kurucunun seçtiği tema, zorluk, ışık, kilit ve giriş tercihlerini konuk menüsüne gönderiyor. Orphans'ta ayarlardan geri dönmeyi, başka temayla yeniden başlamayı ve oturum sonunda yerel tercihlerin korunmasını birlikte sınamak yararlı.
- [Dünya animasyonları](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/World.cs#L739-L757) yarıda duran klip ile son karesine ulaşan klibi ayırıyor. Orphans için karşılaştırma testi, aynı kapı veya çekmeceyi önce kurucunun sonra konuğun hareket bitmeden ters yönde kullanması. Konum, çarpışma ve tekrar kullanılabilme durumları üç ekranda da eşleşmeli.
- [İzleyici tarafı](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/Spectator.cs#L543) eldeki eşya ve ışık için ayrı güncellemeler içeriyor. İki oyuncu arasında geçiş yaparken fener, saklanma kamerası ve eldeki nesnenin aynı anda değişmesi ayrıca kontrol edilmeli.

Bu son üç madde karşılaştırma için test önerileridir. Bu sürümde ev içi davranışlar değiştirilmedi.
