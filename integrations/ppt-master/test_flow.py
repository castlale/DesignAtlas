"""Isolated fixture. Never writes to the real review inbox."""
from argparse import Namespace
import tempfile,shutil,sys,uuid,os,subprocess
from pathlib import Path
from pptx import Presentation
import atlas as a
from render import read,sha,SCRIPTS
def blocked(tag,fn,fragment):
    try: fn()
    except ValueError as err:
        assert fragment in str(err),str(err)
        print('PASS',tag)
    else: raise AssertionError(tag)
def run(tmp,src):
    os.environ['CODEX_THREAD_ID']=str(uuid.uuid4())
    inbox=tmp/'.local/reviews'
    dummy=tmp/'desktop/bridge.py'
    dummy.parent.mkdir()
    shutil.copyfile(a.BRIDGE,dummy)
    a.BRIDGE=dummy
    deck=tmp/src.name
    shutil.copytree(src,deck,ignore=shutil.ignore_patterns('exports','backup','latest.json'))
    folder=next(p.parent for p in (deck/'validation/atlas').glob('*/render.json'))
    state=folder.parent/'latest.json'
    notes=tmp/'notes.json'
    a.write(notes,{k:dict(heading='test',reason='test',tradeoff='test',refs=[]) for k in read(folder/'render.json')['images']})
    def send(parent=None,revision=None):
        return a.process(deck,state,Namespace(action='send',project='test',edition='test',notes=notes,
                     parent=parent,revision=revision,render=folder))['id']
    def receive(intent,partial=False):
        request=read(inbox/key/'request.json')
        rev=uuid.uuid4().hex
        data=dict(id=key,revision=rev,intent=intent,feedback='fixture',
                 choices=[dict(hash=c['hash'],marks=[],decision='open' if partial and i==0 else 'keep') for i,c in enumerate(request['variants'])])
        for name in ('draft','reply'):
            a.write(inbox/key/(name+'.json'),data)
        return rev
    def process(action='publish'):
        return a.process(deck,state,Namespace(action=action,id=key,revision=rev))
    key=send()
    assert (inbox/key/'request.json').exists()
    rev=uuid.uuid4().hex
    blocked('no confirmation',process,'reply.json')
    blocked('duplicate',send,'已有送稿')
    rev=receive('discuss')
    blocked('discuss',process,'整份导出')
    rev=receive('revise')
    assert process('receive')['intent']=='revise'
    blocked('revise',process,'整份导出')
    parent=key
    key=send(parent,rev)
    assert read(inbox/key/'request.json')['parent']==parent
    print('PASS child revision')
    rev=receive('finalize',True)
    blocked('partial selection',process,'整份导出')
    rev=receive('finalize')
    draft=deck/'validation/preview/draft.pptx'
    for path,msg in [(draft,'草稿与校验'),(folder/'page-01.png','预览已变化')]:
        saved=path.read_bytes()
        path.write_bytes(saved+b'changed')
        blocked(msg,process,msg)
        path.write_bytes(saved)
    assert not list((deck/'exports').glob('*.pptx'))
    result=process()
    assert sha(Path(result['path']))==sha(draft) and process()==result
    print('PASS exact draft publish + repeat')
    p=Presentation(draft)
    assert len(p.slides)==4 and all(s.notes_slide.notes_text_frame.text for s in p.slides)
    def flatten(shapes):
        for shape in shapes:
            if hasattr(shape,'shapes'): yield from flatten(shape.shapes)
            else: yield shape
    def title(p):
        return next(s for s in flatten(p.slides[0].shapes) if s.has_text_frame and s.text.strip())
    title(p).text='Edit verification'
    p.save(tmp/'edit.pptx')
    assert title(Presentation(tmp/'edit.pptx')).text=='Edit verification'
    print('PASS edit and reopen; notes on all pages')
if __name__=='__main__':
    with tempfile.TemporaryDirectory(dir=a.ROOT) as t: run(Path(t),Path(sys.argv[1]))
