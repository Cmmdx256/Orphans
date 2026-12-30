# Models and sounds

**English** · [Türkçe](ASSETS.tr.md)

## Traveller

The adult base mesh, shape targets, helper geometry and initial skin weights come from [MakeHuman MPFB](https://github.com/makehumancommunity/mpfb2/tree/30c159e4632ce72a6c0c6ec9650987cf432608cc) under [CC0](https://github.com/makehumancommunity/mpfb2/blob/30c159e4632ce72a6c0c6ec9650987cf432608cc/LICENSE.ASSETS.md). The Orphans generator creates the clothing, prints, hair, texture atlas and the rig, with a chest, ankles, toes, wrists and three joints a finger. The FBX and OT03 game resources share the same geometry.

## Rebuild with Blender 5.2

From the Orphans source directory, run the following in PowerShell with Blender on PATH. The generator checks the four input hashes before use. The two builds save working Blender files in the temporary directory and replace the FBX, albedo PNG and BIN files under Models. Preview images are separate renders.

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

The hair styles, hats, glasses, masks and bags are in Wardrobe.bin. They are built in Blender from simple shapes that follow the finished models, and they use the same texture atlas. Run this after changing a model:

```powershell
blender --background --factory-startup --python-exit-code 1 --python tools/wardrobe.py
```

The game loads embedded assets only. No asset downloads occur at runtime.

## Grandpa

`Models/Grandpa` holds his four figures and his voice lines in the mod's own formats. The project owner supplied the originals. The MIT license of this repository and the CC0 terms above do not cover them, and their rights stay with their makers. Check their terms before you use them elsewhere.

## Recordings

The project owner supplied the recordings below. The MIT license of this repository does not cover them. Check their terms before you use them elsewhere.

`Models/BenOE.wav` plays when ben OE makes somebody drop an item. It was taken from the sound of a video the project owner supplied.

`Models/Opening.wav` is what is heard of the line under the opening title, and `tools/opening_sound.py` makes it. The pen and its click come from two recordings, `freesound_community-writing-with-pen-35109.mp3` and `soundreality-pen-click-411629.mp3`. These are the names of downloads from Pixabay, so check the Pixabay license before publishing them on their own. The drops, the burst and the lamp are synthesized by the script.

`Models/Impact.wav` is heard when a blow of Granny or of Grandpa lands and the player begins to fall. The recording is `u_edtmwfwu7c-metal-pipe-329305.mp3`, which is the name of a Pixabay download as well. The silence at its front is cut off, so that it begins with the contact, and it is 6 dB quieter:

```powershell
ffmpeg -i pipe.mp3 -af "atrim=start=0.243,asetpts=PTS-STARTPTS,volume=-6dB,afade=t=out:st=2.35:d=0.26" -ac 1 -ar 44100 -c:a pcm_s16le Models/Impact.wav
```
