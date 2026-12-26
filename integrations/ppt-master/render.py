"""Render the verified local PPT Master draft with desktop PowerPoint."""
from pathlib import Path
import sys, json, hashlib, math, uuid, subprocess, os
from xml.etree import ElementTree
from zipfile import ZipFile
from PIL import Image
import win32com.client
def sha(p):
    with p.open('rb') as stream:
        return hashlib.file_digest(stream,'sha256').hexdigest()
def read(p):
    return json.loads(p.read_text(encoding='utf-8'))
ROOT=Path(__file__).resolve().parent
SCRIPTS=ROOT/'upstream/skills/ppt-master/scripts'
def verified(deck,native=None):
    if native:
        doc=(deck/'exports'/native).resolve()
        if doc.parent!=deck/'exports' or doc.suffix.lower()!='.pptx' or doc.name!=native:
            raise ValueError('只接受此项目 exports 下原生编辑草稿的文件名')
        return doc,sha(doc)
    preview=deck/'validation/preview'
    doc=preview/'draft.pptx'
    receipt=read(preview/'delivery_receipt.json')
    digest=sha(doc)
    if (digest!=read(preview/'draft_meta.json')['draft_sha256'] or
        digest!=receipt['pptx_sha256'] or receipt['status']!='passed' or receipt['blocking_count']):
        raise ValueError('草稿与校验报告不符，请重新执行 quick-verify')
    return doc,digest

def slide_count(doc):
    with ZipFile(doc) as z:
        xml=ElementTree.fromstring(z.read('ppt/presentation.xml'))
    return len(xml.findall('{*}sldIdLst/{*}sldId'))

def page_layout(count,w,h):
    """Yield sheet filenames and the exact pixel tiles actually used for rendering."""
    if min(count,w,h)<1:
        raise ValueError('没有可用页面或尺寸')
    batch=math.ceil(count/12)
    for start in range(0,count,batch):
        end=min(count,start+batch)
        cols=math.ceil(math.sqrt(end-start))
        rows=math.ceil((end-start)/cols)
        tw,th=w,h
        if batch>1:
            tw=min(w,4096//cols,math.floor(4096*w/h/rows))
            th=min(round(tw*h/w),4096//rows)
            if min(tw,th)<1:
                raise ValueError('联系表无法保留有效页面，请核对页面尺寸')
        name=f'page-{end:02}.png' if batch==1 else f'pages-{start+1:02}-{end:02}.png'
        rects=[(i+1,((i-start)%cols)*tw,((i-start)//cols)*th,tw,th) for i in range(start,end)]
        yield name,(cols*tw,rows*th),rects

def assemble(out,count,w,h,create):
    """Rebuild the page map from page order, never from contact sheet names."""
    images,slides,maps={},{},[]
    for name,size,rects in page_layout(count,w,h):
        target=out/name
        sheet=Image.new('RGB',size,'#cccccc') if create and count>12 else None
        mapped=[]
        for n,x,y,tw,th in rects:
            page=out/f'page-{n:02}.png'
            if page.resolve().parent!=out or page.is_symlink():
                raise ValueError('源页路径无效')
            with Image.open(page) as im:
                if im.size!=(w,h):
                    raise ValueError('源页尺寸已变化')
                if sheet is not None:
                    sheet.paste(im.resize((tw,th),Image.Resampling.LANCZOS),(x,y))
            slides[page.name]=dict(sha256=sha(page),sheet=name,pixels=[x,y,tw,th])
            mapped.append(dict(page=n,x=x/size[0],y=y/size[1],w=tw/size[0],h=th/size[1]))
        if sheet is not None:
            sheet.save(target)
            sheet.close()
        if target.resolve().parent!=out or target.is_symlink():
            raise ValueError('预览路径无效')
        with Image.open(target) as im:
            if im.size!=size:
                raise ValueError('联系表尺寸已变化')
        images[name]=sha(target)
        maps.append(mapped)
    return dict(images=images,slides=slides,pages=maps)

def receipt_hash(deck,out,native,digest):
    path=out/'delivery_receipt.json' if native else deck/'validation/preview/delivery_receipt.json'
    result=read(path)
    if result['pptx_sha256']!=digest or result['status']!='passed' or result['blocking_count']!=0:
        raise ValueError('PPTX 与交付校验回执不符')
    return sha(path)

def snapshot(deck,out,doc,digest,version,native=None):
    count=slide_count(doc)
    with Image.open(out/'page-01.png') as im:
        w,h=im.size
    detail=assemble(out,count,w,h,True)
    if sha(doc)!=digest:
        raise ValueError('生成预览期间草稿变化')
    result=dict(schema=2,draft=digest,powerpoint=version,count=count,size=[w,h],
                receipt=receipt_hash(deck,out,native,digest),**detail)
    if native:
        result['native']=native
    if os.environ.get('CODEX_THREAD_ID'):
        result['thread']=str(uuid.UUID(os.environ['CODEX_THREAD_ID']))
    with (out/'render.json').open('x',encoding='utf-8') as stream:
        json.dump(result,stream,indent=2)
    return result

def render(deck,native=None):
    doc,digest=verified(deck,native)
    out=deck/'validation/atlas'/uuid.uuid4().hex
    out.mkdir(parents=True)
    if native:
        with (out/'delivery.json').open('wb') as fp:
            subprocess.run([sys.executable,'-B','-X','utf8',SCRIPTS/'pptx_delivery_check.py',doc,
                            '--receipt-out',out/'delivery_receipt.json'],
                           stdout=fp,timeout=120,check=True)
        if read(out/'delivery.json')['status']!='passed':
            raise ValueError('原生编辑草稿未通过交付检查')
    pp=win32com.client.DispatchEx('PowerPoint.Application')
    pres=pp.Presentations.Open(str(doc),ReadOnly=-1,Untitled=0,WithWindow=0)
    pages=[]
    try:
        ratio=pres.PageSetup.SlideHeight/pres.PageSetup.SlideWidth
        w,h=1920,round(1920*ratio)
        for i in range(1,pres.Slides.Count+1):
            p=out/f'page-{i:02}.png'
            pres.Slides(i).Export(str(p),'PNG',w,h)
            with Image.open(p) as im:
                im.verify()
            pages.append(p)
        version=pp.Version
    finally:
        pres.Close()
        # PowerPoint can share its COM server with the user's windows.
        del pres,pp
    if not pages or len(pages)!=slide_count(doc) or sha(doc)!=digest:
        raise ValueError('导出期间草稿变化或没有可用页面')
    result=snapshot(deck,out,doc,digest,version,native)
    print(out)
    # Keep the page map and originating conversation in the local manifest only.
    print(json.dumps({k:result[k] for k in ('draft','powerpoint','count','images','native') if k in result}))
if __name__=='__main__':
    render(Path(sys.argv[1]).resolve(),*sys.argv[2:])
