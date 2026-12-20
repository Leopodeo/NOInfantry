"""Independent check of Unity's serialized artist assets, after SaveAssets."""
from pathlib import Path
import re, struct

folder=Path(__file__).resolve().parents[1]/'UnityProject/Blueprinter-Editor/Assets/Blueprinter/Mods/NOInfantryVisuals'
def inspect(p):
    data=p.read_text(encoding="utf-8-sig")
    value=lambda name:re.search(r'\b'+name+r': (\w+)',data)[1]
    vertexCount=int(value('m_VertexCount'))
    referenced=int(value('vertexCount'))
    raw=bytes.fromhex(value('_typelessdata'))
    indices=bytes.fromhex(value('m_IndexBuffer'))
    triangles=list(struct.iter_unpack('<HHH',indices))
    assert len(triangles)*3==int(value('indexCount'))
    highest=max(max(t) for t in triangles)
    assert highest<vertexCount and referenced==vertexCount,(p.name,'stale vertex buffer',vertexCount,highest)
    assert referenced==highest+1 and vertexCount>100
    assert len(raw)==int(value('m_DataSize'))
    if p.stem.endswith(('_IbisTrim','_IbisWeapons')):
        off=((vertexCount*40+15)//16)*16+((vertexCount*8+15)//16)*16
        groups=[struct.unpack_from('<ffffiiii',raw,off+i*32) for i in range(vertexCount)]
        assert all(w[0]>.999 for w in groups),p
        assert all(groups[a][4]==groups[b][4]==groups[c][4] for a,b,c in triangles),(p.name,'cross-bone triangle')
    print(p.stem,vertexCount,len(triangles))
files=sorted(folder.glob('*_Ibis*.asset'))
assert len(files)==20,[p.name for p in files]
for p in files:inspect(p)
print('PASS',len(files),'serialized mesh layers')