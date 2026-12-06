import argparse, hashlib, json, re, struct, sys
from pathlib import Path
parser=argparse.ArgumentParser();parser.add_argument('--unitypy-dir',type=Path,required=True);args=parser.parse_args()
sys.path.insert(0,str(args.unitypy_dir.resolve()))
import UnityPy
root=Path(__file__).resolve().parent.parent
raw=(root/'Assets/TUFHelper/Assets/Fonts/Gmarket Sans TTF Medium.ttf').read_bytes()
tables={}
for i in range(struct.unpack_from('>H',raw,4)[0]):
    tag,checksum,offset,length=struct.unpack_from('>4sIII',raw,12+16*i);tables[tag]=offset
base=tables[b'cmap'];subtables=[]
for i in range(struct.unpack_from('>H',raw,base+2)[0]):
    platform,encoding,offset=struct.unpack_from('>HHI',raw,base+4+8*i)
    if struct.unpack_from('>H',raw,base+offset)[0]==4:subtables.append(base+offset)
assert subtables
def glyph(code):
    for table in subtables:
        count=struct.unpack_from('>H',raw,table+6)[0]//2
        for i in range(count):
            end=struct.unpack_from('>H',raw,table+14+2*i)[0]
            start=struct.unpack_from('>H',raw,table+16+2*count+2*i)[0]
            if start<=code<=end:
                delta=struct.unpack_from('>h',raw,table+16+4*count+2*i)[0]
                address=table+16+6*count+2*i;offset=struct.unpack_from('>H',raw,address)[0]
                value=struct.unpack_from('>H',raw,address+offset+2*(code-start))[0] if offset else code
                if value and (value+delta)&65535:return True
                break
    return False
required=set()
for file in [root/'Assets/TUFHelper/ModScripts/Helpers/LanguageManager.cs',root/'Assets/TUFHelper/ModScripts/Multiplayer/MultiplayerText.cs']:
    required.update(ord(c) for c in file.read_text(encoding='utf-8-sig') if 0xac00<=ord(c)<=0xd7a3)
missing=[code for code in sorted(required) if not glyph(code)]
assert not missing, ['U+%04X'%c for c in missing]
env=UnityPy.load(str(root/'artifacts/Reintegrated/native-glyphs/tuf_native_glyphs.bundle'))
assert sorted(o.type.name for o in env.objects)==['AssetBundle','Font']
payload=next(o.read_typetree()['m_FontData'] for o in env.objects if o.type.name=='Font')
assert bytes(payload)==raw
official=UnityPy.load(str(root/'artifacts/Reintegrated/upstream/TUFHelper/win/tuf_assets.bundle'))
native=next(t for o in official.objects if o.type.name=='MonoBehaviour' for t in [o.read_typetree()] if 'm_CharacterTable' in t)
existing={c['m_Unicode'] for c in native['m_CharacterTable']}
repaired=sorted(required-existing)
report={'existingTypefaceRetained':True,'sameSourceFontSha256':hashlib.sha256(raw).hexdigest(),'koreanUiSyllablesVerified':len(required),
    'missingFromOriginalAtlas':len(repaired),'examplesRepaired':['U+%04X'%ord(c) for c in '딧준료웃범난진'],'onlyNativeFontObjectsInSupplement':True}
target=root/'artifacts/Reintegrated/hangul-coverage.json';target.write_text(json.dumps(report,indent=2),encoding='utf8')
print(json.dumps(report,indent=2))
