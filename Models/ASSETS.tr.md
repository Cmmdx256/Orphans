# Modeller ve sesler

[English](ASSETS.md) · **Türkçe**

## Traveller

Yetişkin temel beden, biçim hedefleri, yardımcı geometri ve ilk eklem ağırlıkları [MakeHuman MPFB](https://github.com/makehumancommunity/mpfb2/tree/30c159e4632ce72a6c0c6ec9650987cf432608cc) projesinden, [CC0](https://github.com/makehumancommunity/mpfb2/blob/30c159e4632ce72a6c0c6ec9650987cf432608cc/LICENSE.ASSETS.md) ile gelir. Orphans üreticisi kıyafetleri, baskıları, saçı, doku atlasını ve iskeleti yapar. İskelette göğüs, ayak bilekleri, ayak parmakları, el bilekleri ve parmak başına üç eklem vardır. FBX ve OT03 oyun dosyaları aynı geometriyi paylaşır.

## Blender 5.2 ile yeniden oluşturma

Blender PATH içindeyken, Orphans kaynak klasöründe aşağıdakileri PowerShell ile çalıştır. Üretici, kullanmadan önce dört girdinin özetini denetler. İki derleme çalışma dosyalarını geçici klasöre kaydeder ve Models altındaki FBX, albedo PNG ve BIN dosyalarını yeniler. Önizleme resimleri ayrıca çekilir.

```powershell
$work = Join-Path $env:TEMP ('Orphans-MPFB-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
$url = 'https://raw.githubusercontent.com/makehumancommunity/mpfb2/30c159e4632ce72a6c0c6ec9650987cf432608cc/src/mpfb/data'
foreach ($asset in @('3dobjs/base.obj', 'rigs/standard/weights.game_engine.json',
    'targets/macrodetails/caucasian-female-young.target.gz',
    'targets/macrodetails/caucasian-male-young.target.gz')) {
    Invoke-WebRequest "$url/$asset" -OutFile (Join-Path $work (Split-Path $asset -Leaf))
}
blender --background --factory-startup --python-exit-code 1 --python tools/survivor.py -- "$work"
blender --background --factory-startup --python-exit-code 1 --python tools/survivor.py -- "$work" --male
dotnet run --project tests -c Release
```

Saç modelleri, şapkalar, gözlükler, maskeler ve çantalar Wardrobe.bin içindedir. Blender'da bitmiş modellere uyan basit biçimlerden yapılır ve aynı doku atlasını kullanır. Bir modeli değiştirdikten sonra şunu çalıştır:

```powershell
blender --background --factory-startup --python-exit-code 1 --python tools/wardrobe.py
```

Oyun yalnız eklentinin içindeki dosyaları yükler. Çalışırken hiçbir şey indirmez.

## Dede

`Models/Grandpa` klasöründe dedenin dört görünüşü ve ses kayıtları, modun kendi biçiminde durur. Asıllarını projenin sahibi verdi. Bu deponun MIT lisansı ve yukarıdaki CC0 koşulları onları kapsamaz, hakları yapanlarındır. Başka bir yerde kullanmadan önce koşullarına bak.

## Ses kayıtları

Aşağıdaki kayıtları projenin sahibi verdi. Bu deponun MIT lisansı onları kapsamaz. Başka bir yerde kullanmadan önce koşullarına bak.

`Models/BenOE.wav`, ben OE birinin eşyasını düşürünce çalar. Projenin sahibinin verdiği bir videonun sesinden alındı.

`Models/Opening.wav`, açılıştaki yazının altındaki satırın sesidir ve `tools/opening_sound.py` ile yapılır. Kalemin yazışı ve tıklaması iki kayıttan gelir: `freesound_community-writing-with-pen-35109.mp3` ve `soundreality-pen-click-411629.mp3`. Bu adlar Pixabay indirmelerinin adlarıdır, tek başlarına yayınlamadan önce Pixabay lisansına bak. Damlaları, patlamayı ve lambayı betik kendisi üretir.

`Models/Impact.wav`, Granny'nin ya da dedenin vuruşu değip oyuncu düşmeye başlarken çalar. Kayıt `u_edtmwfwu7c-metal-pipe-329305.mp3` dosyasıdır ve bu da bir Pixabay indirmesinin adıdır. Temasla başlasın diye baştaki sessizlik kesildi ve ses 6 dB kısıldı:

```powershell
ffmpeg -i pipe.mp3 -af "atrim=start=0.243,asetpts=PTS-STARTPTS,volume=-6dB,afade=t=out:st=2.35:d=0.26" -ac 1 -ar 44100 -c:a pcm_s16le Models/Impact.wav
```
