"""Recover only the existing Gmarket TTF, with an independent CAB and no old UI."""
import argparse, hashlib, json, struct, sys
from pathlib import Path
parser=argparse.ArgumentParser()
parser.add_argument('--unitypy-dir',type=Path,required=True)
args=parser.parse_args()
sys.path.insert(0,str(args.unitypy_dir.resolve()))
import UnityPy
root=Path(__file__).resolve().parent.parent
source=root/'ThunderKit/AssetBundleStaging/tuf_assets.bundle'
env=UnityPy.load(str(source))
font_obj=next(o for o in env.objects if o.type.name=='Font' and o.read().m_Name=='Gmarket Sans TTF Medium')
font=font_obj.read_typetree(); raw=bytes(font['m_FontData'])
# Verify the actual typeface, independently of the Unity object's name.
tables={}
for i in range(struct.unpack_from('>H',raw,4)[0]):
    tag,checksum,offset,length=struct.unpack_from('>4sIII',raw,12+16*i);tables[tag]=(offset,length)
offset,length=tables[b'name']; names=[]
fmt,count,strings=struct.unpack_from('>HHH',raw,offset)
for i in range(count):
    platform,encoding,language,kind,size,start=struct.unpack_from('>HHHHHH',raw,offset+6+12*i)
    if kind in (1,16):
        data=raw[offset+strings+start:offset+strings+start+size]
        names.append(data.decode('utf-16-be' if platform in (0,3) else 'latin1',errors='replace'))
assert any('Gmarket' in n for n in names), names
for k in ('m_DefaultMaterial','m_Texture'):font[k]={'m_FileID':0,'m_PathID':0}
font['m_FallbackFonts']=[];font_obj.save_typetree(font)
bundle_obj=next(o for o in env.objects if o.type.name=='AssetBundle')
bundle=bundle_obj.read_typetree()
ptr={'m_FileID':0,'m_PathID':font_obj.path_id}
bundle['m_Name']='tuf_native_glyphs.bundle'
if 'm_AssetBundleName' in bundle:bundle['m_AssetBundleName']='tuf_native_glyphs.bundle'
bundle['m_Container']=[('assets/tufhelper/assets/fonts/gmarket sans ttf medium.ttf',{'preloadIndex':0,'preloadSize':1,'asset':ptr})]
bundle['m_PreloadTable']=[ptr]
if 'm_MainAsset' in bundle:bundle['m_MainAsset']={'preloadIndex':0,'preloadSize':0,'asset':{'m_FileID':0,'m_PathID':0}}
if 'm_Dependencies' in bundle:bundle['m_Dependencies']=[]
bundle_obj.save_typetree(bundle)
asset=font_obj.assets_file;asset.objects={font_obj.path_id:font_obj,bundle_obj.path_id:bundle_obj}
bundle_file=next(iter(env.files.values()))
cab='CAB-'+hashlib.sha256(raw+b'TUFHelper-native-glyphs').hexdigest()[:32]
bundle_file.files={cab:asset};asset.name=cab
output=root/'artifacts/Reintegrated/native-glyphs/tuf_native_glyphs.bundle'
output.parent.mkdir(parents=True,exist_ok=True);output.write_bytes(bundle_file.save(packer='lz4'))
saved=UnityPy.load(str(output))
assert sorted(o.type.name for o in saved.objects)==['AssetBundle','Font']
saved_font=next(o.read_typetree() for o in saved.objects if o.type.name=='Font')
assert bytes(saved_font['m_FontData'])==raw
report={'typeface':names,'fontSha256':hashlib.sha256(raw).hexdigest(),'bundleSha256':hashlib.sha256(output.read_bytes()).hexdigest(),'cab':cab,
    'objects':['AssetBundle','Font'],'sourceBundleSha256':hashlib.sha256(source.read_bytes()).hexdigest(),'sameTypefaceAsCurrentUI':True}
(output.parent/'glyph-audit.json').write_text(json.dumps(report,indent=2),encoding='utf8')
print(json.dumps(report,indent=2))
