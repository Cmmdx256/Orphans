# Orphans 0.7.7 — Tailscale ve lobi testi

[English](TAILSCALE-TEST.md) · **Türkçe**

## Sonuç

Aynı Windows bilgisayarında iki Granny 1.3.5 süreci, cihazın Tailscale IPv4 adresi ve TCP 38641 üzerinden şifreli bir oturum açtı. Windows bağlantı tablosunda konuğun hedef adresinin Tailscale adresiyle eşleştiği doğrulandı. İki oyun da aynı bilgisayarda çalıştığından bu test, uzak bir cihazın bağlantısını, ağ izinlerini, internet gecikmesini veya bir Steam oturumunu doğrulamaz.

## Denemeler

- Kurucu doğrudan IP odası oluşturdu. Adresi davete ekledi. Konuk daveti, adresi, portu ve şifre gereksinimini doğru okudu. Gerçek davetler ve IP adresleri bu raporda saklanmıyor.
- Kurucu ilk denemede konuk hazır olmadan başlayamadı. Konuk F8 ile hazır olunca kurucu F1 ile ayarlara geçti. Konukta zorluk ve tema kilitliydi. Kurucu zorluğu değiştirip geri aldığında konukta aynı sıra izlendi.
- İlk turda giriş sahnesi normal süresinde bitti. İkinci turda test kodu kurucuyu ev sahnesine geçirdi ve konuk onu takip etti. İki turda da evde iki oyuncu aynı ayarlarla oynama aşamasına ulaştı. Ölçümler kare düzeyinde eşzamanlılık iddiası taşımaz.
- Her iki tarafta sırayla yerel duraklatma paneli açıldı. Oyun saati ilerledi, oda iki kişilik kaldı ve panel kapandı. Konuk oyunun ana menü düğmesini kullandığında kurucu evde oynamaya devam etti.
- Üçüncü turda `clickSkipButton` giriş başladıktan yaklaşık 6 saniye sonra her iki süreçte etkinleşti. [Diğer mod](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/GameFlow.cs#L228-L240) konukta bu bileşeni kapatıyor. Orphans’ta aynı kısıt bulunmuyor. Konuğun gerçekten sahne atlayıp atlayamadığı tuşla denenmedi.

## Yöntem ve sınırlar

Orphans kaynakları ayrı bir oyun kopyasında test girişleriyle derlendi. Ağ iletişimini sağlayan Room.cs değiştirilmedi. Test, sistem panosu yerine geçici bir dosya kullandı. Tuş eylemleri ve duraklatma paneli programla tetiklendi. Fiziksel Esc tuşu, gerçek pano ve arkadaşın bilgisayarı sınanmadı. Kurulu oyun dosyaları, Tailscale ve güvenlik duvarı ayarları değiştirilmedi.

## Paylaşılan depoyla karşılaştırma

- [Granny MP bağlantı kodu](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Net/Session.cs#L140-L156) Steam üzerinden oyun verisi taşıyabiliyor. Doğrudan bağlantının [varsayılan portu UDP 27777](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Core/Cfg.cs#L100).
- Orphans'ta [Steam lobisi](SteamMenu.cs) keşif ve davet sağlar. Steam odası açmak için aktarıcı gerekir. [Doğrudan IP](Room.cs) ise TCP kullanır. Tailscale için Orphans Service gerekmez. Tüm oyuncular aynı Orphans sürümünü kullanmalı.
- [Diğer modun F1 menüsünde](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/UI/LobbyUI.cs#L1087-L1102) Başlat düğmesi kurucunun ayarlarını onaylar. Orphans'ta F1 veya F9 önce oyun ayarlarını açar. Kurucu Devam'a basınca konuklar otomatik ilerler.
