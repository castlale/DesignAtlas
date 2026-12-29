"""Pack the tested resources for a local user. Refuse unexpected archive paths or missing font files."""
import re,sys,json,zipfile,tarfile
from hashlib import sha256
from pathlib import Path
import build,prepare

def bundle(downloads,destination):
    source=build.HERE
    expected=dict(build.pages())
    assert all((source/k).read_bytes()==v.encode() for k,v in expected.items())
    items={}
    def add(key,data):
        assert key not in items and re.fullmatch(r'[a-zA-Z0-9][\w./-]*',key,re.ASCII) and '..' not in key
        items[key]=data
    for name in ['README.md','edition.json','sources.json','build.py','prepare.py','pack.py',*expected]:
        add(name,(source/name).read_bytes())
    for folder in ('templates','vendor','art','tests'):
        for file in sorted((source/folder).rglob('*')):
            if not file.is_file() or '__pycache__' in file.parts: continue
            assert file.resolve()==file
            add(file.relative_to(source).as_posix(),file.read_bytes())
    for key,meta in build.ORIGINS['packages'].items():
        with prepare.verified(downloads,key,meta) as t:
            if key.startswith('fontsource-variable-'):
                family=key.removeprefix('fontsource-variable-')
                base='full-fonts/'+family+'/'
                css=prepare.member(t,'index.css')
                add(base+'index.css',css)
                add(base+'LICENSE.txt',prepare.member(t,'LICENSE'))
                links=re.findall(r'url\(\./(files/[-a-z0-9.]+)\)',css.decode())
                assert links and len(links)==css.count(b'url(')
                if family=='fraunces':
                    italic=prepare.member(t,'wght-italic.css')
                    add(base+'wght-italic.css',italic)
                    extra=re.findall(r'url\(\./(files/[-a-z0-9.]+)\)',italic.decode())
                    assert extra and len(extra)==italic.count(b'url(')
                    links+=extra
                for name in set(links):add(base+name,prepare.member(t,name))
        add('upstream/'+key+'.tgz',(downloads/(key+'.tgz')).read_bytes())
    for accession,item in build.ORIGINS['art'].items():
        add('upstream/'+accession+'-web.jpg',items['art/'+item['filename']])
    for name,content in items.items():
        if name.endswith(('.md','.html','.js','.py','.css','.txt','.json')):
            assert not re.search(br'(?i)(?:[A-Z]:[\\/]users[\\/]|file:///[a-z]:)',content),name
    add('SHA256SUMS.txt',''.join(sha256(v).hexdigest()+'  '+k+'\n' for k,v in sorted(items.items())).encode())
    destination.parent.mkdir(exist_ok=True,parents=True)
    with zipfile.ZipFile(destination,'x',compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
        for key,data in sorted(items.items()):
            # Skip re-compression of WOFF2 and upstream archives.
            z.writestr(key,data,compress_type=zipfile.ZIP_STORED if key.endswith(('.woff2','.tgz')) else zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(destination) as z:
        assert z.testzip() is None and len(z.namelist())==len(items)
        for key,data in items.items():assert data==z.read(key)
    print('verified',len(items),'files;',destination.stat().st_size,'bytes;',sha256(destination.read_bytes()).hexdigest())
if __name__=='__main__':
    bundle(Path(sys.argv[1]),Path(sys.argv[2]))
