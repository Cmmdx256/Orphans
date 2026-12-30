# Orphans çok oyunculu

[English](AGENTS.md) · **Türkçe**

Ortak dünya kuralı: Tek oyunculudaki orijinal oyun bileşenleri ve olayları esastır. Bir oyuncunun ortak dünyada yaptığı değişiklik, geri alındığında da dahil, kurucuda, tüm istemcilerde ve izleyicilerde aynı sonucu vermelidir. Durumu, animasyonu, sesi, çarpışmayı ve görünürlüğü birlikte kontrol et.

Fark edilme, saklanma, tuzak, hasar, ölüm, kaçış ve yerel tuşlar oyuncu başına ayrı kalır. Yerel grafikleri, dili, duraklatma menüsünü ve ışığı koru. Ortak değişiklikleri kurucu doğrular ve kesin sonucu o yayınlar. İzleyici hiçbir zaman oynanış girdisi göndermez. Her değişikliği hem konuk hem kurucu başlatarak dene; geri almayı, bağlantı kopmasını ve ertesi günü de kat. Doğrulanmayan durumları yaz. Oyun varlıklarını, kimlikleri, hesap sırlarını ya da oyuncuların doğrudan IP adreslerini asla dağıtma.

Güvenilen istemci alfası: kurucu paket yapısını, oyuncu listesini, aşamayı ve oyuncu başına durumu denetler, ama konuklardan gelen genel Flag/Active değişikliklerinin bulmaca kurallarına uygunluğu denetlenmez. Odaları yalnız güvenilen oyuncularla kullan. Sıkı bir kip, bu değişiklikleri uygulamadan önce nesne başına yakınlık ve bulmaca koşulu denetimi eklemelidir. Hile koruması eklemek için oyunun özgün eşitleme kuralını sessizce zayıflatma.

Belgeler İngilizce ve Türkçe tutulur. Bir belgenin iki sürümünü birlikte değiştir.
