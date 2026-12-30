# Orphans servisi

[English](ACCOUNTS.md) · **Türkçe**

Yayınlanan servis arşivini kullanıyorsan .NET 10 ASP.NET Core çalışma zamanını kur ve arşivi açtığın klasörde `dotnet Orphans.Service.dll` komutunu çalıştır.

Aktarıcı, isteğe bağlı tarayıcıyla giriş adreslerinden bağımsızdır. .NET 10 SDK ile derle. `dotnet run --project service` aktarıcıyı yerel 38642 portunda ve varsayılan ASP.NET web sunucusunu başlatır. Ayrı bir kurulum için ORPHANS_BIND değişkenini servis arayüzüne bağla, ORPHANS_PORT değişkenine 1024 ile 65535 arasında bir TCP portu yaz ve güvenlik duvarını yalnız kendi grubuna aç. Servisin adresini ve portunu, örneğin `relay.example.org:38642`, her oyuncunun cmmdx256/plugins/relay.txt dosyasına yaz. Bir oyuncunun adresi görünmesin diye oyunculardan ayrı bir makine kullan. İnternette doğrudan bağlantıya geri dönüş desteklenmez.

Aktarıcı ve mod aynı sürümden olmalı. 0.11.0 aktarıcı protokolünü değiştirdi, eski sürümlerin aktarıcıları onunla çalışmaz. Bir odayı yalnız onu kuran kaydedebilir. Aktarıcı her konuk için kurucuya adres yerine rastgele görünen bir etiket verir. Kurucu bu etiketle şifre denemelerini sınırlar ve çıkardığı oyuncuyu dışarıda tutar. Aktarıcı yeniden başlayınca etiket değişir.

Oda kaydı, içeriği anlaşılmayan bir buluşma özetidir. Kurucunun kimliğini sabitlenmiş ayrı bir TLS bağlantısı doğrular ve özel bilet aktarıcının içinden bu bağlantıyla geçer. Aktarıcı uç adreslerini, zamanlamayı ve trafik boyutlarını görür. Bağlantıları bozabilir. Yerleşik bağlantı ve hız sınırları özel bir deneme için uygundur. Uygun ağ denetimlerinin arkasında kur. Gövdeleri, başlıkları, davet kodlarını, çerezleri ve sorgu metinlerini günlüğe yazma.

## İsteğe bağlı sağlayıcı kurulumu

Hesap adreslerini kapatmak için ORPHANS_ACCOUNTS_ORIGIN değişkenini boş bırak. Kullanacaksan Kestrel'i güvenilen bir HTTPS sertifikası ve HTTPS bağlantısıyla ayarla. Servis HTTPS şemasını ve adresi doğrudan denetler. ORPHANS_ACCOUNTS_ORIGIN değişkenine yol eklemeden tam HTTPS adresini yaz. Aynı adresi cmmdx256/plugins/accounts.txt dosyasına kaydet. Oyuncular bu işletmeciye güvenmeli. Uygulama bilgilerini yalnız işletmeci, sunucunun ortam değişkenleriyle verir.

- [Epic web yetkilendirmesi](https://dev.epicgames.com/docs/web-api-ref/authentication) ORPHANS_EPIC_CLIENT_ID, ORPHANS_EPIC_CLIENT_SECRET ve ORPHANS_EPIC_DEPLOYMENT_ID değişkenlerini kullanır. Yönlendirme adresi olarak kendi adresine /accounts/epic ekleyip kaydet ve basic_profile iznini aç.
- [Game Jolt imzalı istekleri](https://gamejolt.com/game-api/doc/construction) ORPHANS_GAMEJOLT_GAME_ID ve ORPHANS_GAMEJOLT_PRIVATE_KEY değişkenlerini kullanır. Tarayıcı formu bir kullanıcı adı ve oyun belirteci alır. Servis bu belirteci [kimlik doğrulama isteğini](https://gamejolt.com/game-api/doc/users/auth) göndermek için kullanır. Asla şifre girme. Özel anahtarları asla modun içine koyma.

Geçici giriş denemesi üç dakika sonra düşer. Giriş başlatma IP başına dakikada 8 ile, açık denemeler toplamda 64 ve IP başına 8 ile sınırlıdır. Süresi dolan denemeler yeni giriş kabul edilmeden önce silinir. Moda yalnız temizlenmiş bir görünen ad geçer. Odadakiler takma ad seçebilir, bu yüzden hesap adları bir ayrıcalık vermez. Sağlayıcı girişleri ve hesap sahipliği canlı uygulamalarla doğrulanmadı. Epic arkadaşları ve sosyal davetler yapılmadı.
