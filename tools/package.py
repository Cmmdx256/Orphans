"""Build a portable release from a clean Orphans build and pinned upstream archives."""
from argparse import ArgumentParser
from hashlib import sha256
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZipFile, ZIP_DEFLATED

root = Path(__file__).resolve().parents[1]
version = ElementTree.parse(root/'Orphans.csproj').findtext('PropertyGroup/Version')
parser = ArgumentParser()
parser.add_argument('inputs', type=Path, help='Directory containing loader.zip, runtime.zip and BepInEx-LICENSE.txt')
parser.add_argument('output', type=Path)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)

def checked(name, expected):
    path = args.inputs/name
    if sha256(path.read_bytes()).hexdigest() != expected.lower():
        raise ValueError(f'Unexpected SHA-256 for {name}')
    return path

loader = checked('loader.zip', '0DB23E255F957D8C8E1EB5FA4C3A02487B14B9440EB2864ABF30E9EC76CA1F60')
runtime = checked('runtime.zip', 'C077CCC342C5571CEB7A3C06D1DFBC99B989ED5A6E0F3A0B0B450531C1259615')
license_file = checked('BepInEx-LICENSE.txt', 'F2CECA48AF033D8ADF337A8F9453E633CFAD10A1F8C9FEC2E5AE55A2D8FFE952')
plugin = root/'bin/Release/net6.0/Orphans.dll'
if not plugin.is_file():
    raise FileNotFoundError('Run build.ps1 before packaging')

prefix = args.output / ('Orphans-v' + version)
with ZipFile(loader) as base, ZipFile(runtime) as dotnet, ZipFile(str(prefix)+'-win64.zip', 'w', ZIP_DEFLATED) as z:
    z.writestr('winhttp.dll', base.read('winhttp.dll'))
    z.writestr('doorstop_config.ini', base.read('doorstop_config.ini').replace(b'= BepInEx', b'= cmmdx256').replace(b'= dotnet', b'= cmmdx256\\runtime'))
    for path in base.namelist():
        if path.startswith('BepInEx/core/') and path.endswith(('.dll', '.dll.config')):
            z.writestr(path.replace("BepInEx/", "cmmdx256/", 1), base.read(path))
        elif path.startswith(('dotnet/Microsoft.Extensions.', 'dotnet/Microsoft.Bcl.')) and path.endswith('.dll'):
            z.writestr('cmmdx256/runtime/' + Path(path).name, base.read(path))
    for path in dotnet.namelist():
        if path.startswith('shared/Microsoft.NETCore.App/6.0.36/') and path.endswith(('.dll', '.json')):
            z.writestr('cmmdx256/runtime/' + Path(path).name, dotnet.read(path))
    z.writestr('cmmdx256/config/BepInEx.cfg', '[Logging.Console]\r\nEnabled = false\r\n')
    z.write(plugin, 'cmmdx256/plugins/Orphans.dll')
    z.write(root/'INSTALL.txt', 'cmmdx256/Orphans/INSTALL.txt')
    z.write(root/'KURULUM.txt', 'cmmdx256/Orphans/KURULUM.txt')
    z.write(root/'LICENSE', 'cmmdx256/Orphans/LICENSE')
    z.write(license_file, 'cmmdx256/Orphans/BepInEx-LICENSE.txt')
    for filename in ('LICENSE.txt', 'ThirdPartyNotices.txt'):
        z.writestr('cmmdx256/Orphans/'+filename, dotnet.read(filename))

with ZipFile(str(prefix)+'-source.zip', 'w', ZIP_DEFLATED) as z:
    for name in ('*.cs','*.csproj','*.ps1','README*.md','LICENSE','.gitignore','.gitattributes','KURULUM.txt',
                 'TEST-NOTLARI.md','TEST-NOTES.md','REPO-INCELEMESI.md','REPO-REVIEW.md','TAILSCALE-TEST*.md','AGENTS*.md','INSTALL.txt','service/*.md','service/*.cs','service/*.csproj','tests/*.cs','tests/*.csproj','tools/package.py','tools/survivor.py','tools/wardrobe.py','tools/ben_oe.py','tools/opening_sound.py','tools/ben_oe_label.ps1','Models/*.label','Models/BenOE.fbx','Models/BenOE.bin','Models/BenOE.png','Models/BenOE.wav','Models/Opening.wav','Models/Impact.wav','Models/Traveller*.fbx','Models/Traveller*.bin','Models/Traveller*.png','Models/Wardrobe.*','Models/Grandpa/*','Models/ASSETS*.md','.github/workflows/*.yml'):
        for file in sorted(root.glob(name)):
            z.write(file, file.relative_to(root))

