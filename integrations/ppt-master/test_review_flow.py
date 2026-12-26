"""PPT handoff fixtures. Copies the approved sample and review CLI to a disposable sandbox.

Supply a four-slide test deck with verified draft and page previews.
--powerpoint additionally checks hidden, read-only COM rendering of two isolated files.
"""
from argparse import ArgumentParser, Namespace
from pathlib import Path
from unittest.mock import patch
import json
import os
import shutil
import subprocess
import sys
import tempfile
import uuid

from PIL import Image
from pptx import Presentation

import atlas as a
import render as r

def uid():
    return uuid.uuid4().hex

def denied(label, func, fragment=None):
    try:
        func()
    except ValueError as err:
        if fragment and fragment not in str(err):
            raise
        print('PASS',label)
    else:
        raise AssertionError(label)

def test_layout(tmp):
    for count in [1,12,13,21,25]:
        root=tmp/f'pages-{count}'
        root.mkdir()
        with Image.new('RGB',(84,48),'white') as image:
            for n in range(count):
                image.save(root/f'page-{n+1:02}.png')
        mapped=r.assemble(root,count,84,48,True)
        assert r.assemble(root,count,84,48,False)==mapped
        assert len(mapped['images'])<=12
        assert sum(len(p) for p in mapped['pages'])==count
        if count==21:
            assert len(mapped['images'])==11
            assert [p['page'] for p in mapped['pages'][2]]==[5,6]
            assert mapped['slides']['page-06.png']['pixels']==[84,0,84,48]
        print('PASS page map',count,len(mapped['images']))

def notes_change(path,deck,folder):
    saved=path.read_bytes()
    ppt=Presentation(path)
    ppt.slides[0].notes_slide.notes_text_frame.text='Revised notes only'
    ppt.save(path)
    denied('changed notes rejected',lambda:a.checked(deck,folder))
    path.write_bytes(saved)

def run(tmp,src,use_com):
    os.environ['CODEX_THREAD_ID']=str(uuid.uuid4())
    # review.py locates its default inbox relative to bridge.py. Copy both.
    testdesktop=tmp/'desktop'
    testdesktop.mkdir()
    for script in ['review.py','bridge.py']:
        path=a.REVIEW.with_name(script)
        if path.is_file():
            shutil.copyfile(path,testdesktop/script)
    a.REVIEW=testdesktop/'review.py'
    a.BRIDGE=testdesktop/'bridge.py'
    inbox=tmp/'.local/reviews-v2'
    test_layout(tmp)

    deck=tmp/src.name
    shutil.copytree(src,deck,ignore=shutil.ignore_patterns('backup','exports','atlas'))
    base=deck/'validation/atlas'
    doc,digest=r.verified(deck)
    if use_com:
        r.render(deck)
        folder=next(base.glob('*/render.json')).parent
    else:
        folder=base/uid()
        folder.mkdir(parents=True)
        old=next((src/'validation/atlas').glob('*/render.json')).parent
        for p in old.glob('page-*.png'):
            shutil.copyfile(p,folder/p.name)
        r.snapshot(deck,folder,doc,digest,'offline')
    data,_=a.checked(deck,folder)
    assert data['count']==4
    def command(action,**kwargs):
        return a.modern(deck,Namespace(action=action,**kwargs))
    assert command('inspect',render=folder)['sha256']==digest
    notes_change(doc,deck,folder)
    (deck/'exports').mkdir(exist_ok=True)
    native=deck/'exports/native-test.pptx'
    shutil.copyfile(doc,native)
    if use_com:
        r.render(deck,native.name)
        native_dir=next(p.parent for p in base.glob('*/render.json') if p.parent!=folder)
        assert a.checked(deck,native_dir)[0]['native']==native.name
        notes_change(native,deck,native_dir)
        print('PASS new + native desktop rendering and receipt')
    with patch.dict(os.environ,CODEX_THREAD_ID=str(uuid.uuid4())):
        denied('wrong chat',lambda:command('record-local',render=folder,file=native))
    denied('outside exports',lambda:command('record-local',render=folder,file=doc))
    assert command('record-local',render=folder,file=native)['status']=='recorded'
    assert not inbox.exists()
    print('PASS local reconciliation with no Atlas round')

    notes=tmp/'notes.json'
    a.write(notes,{n:dict(heading='heading',reason='reason',tradeoff='tradeoff',refs=[])
                   for n in data['images']})
    initial=dict(key=uid(),render=folder,project='Test',edition='A',question='Whole deck?',notes=notes,
                 parent=None,revision=None,claim=None,work=None)
    send=lambda **opts:command('review',**(initial|opts))
    key=initial['key']
    real=a.review
    def drop_send(*args):
        real(*args)
        raise ValueError('lost response')
    with patch.object(a,'review',drop_send):
        denied('dropped send',send,'lost response')
    assert (inbox/key/'request.json').exists()
    assert not r.read(base/f'requests/{key}.json')['ready']
    assert send()==send()
    denied('conflicting id',lambda:send(question='different'))
    assert not (base/'latest.json').exists()
    assert command('inspect',render=folder)['requests']==[key]
    denied('local channel cannot overwrite linked round',lambda:command('record-local',render=folder,file=native))
    print('PASS send replay, immutable request and independent index')

    def submit(k,intent,partial=False,base_rev=None,mark=None):
        item=r.read(inbox/k/'request.json')
        choices=[dict(hash=v['hash'],decision='open' if partial and i==0 else 'keep',marks=[])
                 for i,v in enumerate(item['variants'])]
        if mark:
            choices[2]['marks']=[mark]
        reply=dict(id=k,revision=uid(),choices=choices,intent=intent,feedback='demo')
        args=[sys.executable,'-B','-X','utf8',a.REVIEW,'submit',k,'--channel','atlas']
        if base_rev:
            args+=['--base',base_rev]
        task=subprocess.run(args,input=json.dumps(reply),text=True,encoding='utf-8',capture_output=True,timeout=25)
        if task.returncode:
            raise ValueError(task.stderr)
        return json.loads(task.stdout)['revision']
    denied('partial deck selection',lambda:submit(key,'finalize',True))
    rev=submit(key,'revise')
    claim=uid()
    def handle(action='receive-v2',file=None):
        return command(action,id=key,revision=rev,claim=claim,file=file)
    assert handle()['intent']=='revise'
    denied('revise is not publish',lambda:handle('publish-v2'))
    child=uid()
    assert send(key=child,parent=key,revision=rev,claim=claim,edition='B')['work']==key
    assert a.review('status',key)['result']['id']==child
    print('PASS child link')
    key=child
    rev=submit(key,'finalize')
    claim=uid()
    assert handle()['intent']=='finalize'
    notes_change(doc,deck,folder)
    def block_finish(*args):
        if args[0]=='finish':
            raise ValueError('finish interrupted')
        return real(*args)
    with patch.object(a,'review',block_finish):
        denied('crash before receipt',lambda:handle('publish-v2'),'finish interrupted')
    done=handle('publish-v2')
    assert done==handle('publish-v2') and done['sha256']==digest
    assert len(list((deck/'exports').glob('*.pptx')))==2
    assert a.review('status',key)['phase']=='delivered'
    print('PASS one output despite lost finish receipt, idempotent retry')
    key=send(key=uid(),edition='C')['id']
    rev=a.review('submit',key,'--channel','chat','--intent','finalize')['revision']
    claim=uid()
    assert handle()['channel']=='chat'
    denied('no automatic chat publish',lambda:handle('publish-v2'),'--file')
    assert handle('publish-v2',Path(done['path']))==done
    print('PASS explicit chat file reconciliation')
    key=send(key=uid(),edition='D')['id']
    rev=submit(key,'finalize')
    claim=uid()
    assert handle()['intent']=='finalize'
    a.review('withdraw',key,'--channel','chat','--revision',rev)
    denied('withdrawal blocks publication',lambda:handle('publish-v2'))
    assert len(list((deck/'exports').glob('*.pptx')))==2
    if use_com:
        long_file=deck/'exports/long-native.pptx'
        deck21=Presentation()
        for i in range(21):
            slide=deck21.slides.add_slide(deck21.slide_layouts[0])
            slide.shapes.title.text=f'PPT review fixture {i+1}'
            slide.notes_slide.notes_text_frame.text=f'Page {i+1}'
        deck21.save(long_file)
        r.render(deck,long_file.name)
        long_dir=next(p.parent for p in base.glob('*/render.json') if r.read(p).get('native')==long_file.name)
        manifest,_=a.checked(deck,long_dir)
        assert manifest['count']==21 and len(manifest['images'])==11
        assert manifest['slides']['page-06.png']['sheet']=='pages-05-06.png'
        a.write(notes,{n:dict(heading='long',reason='mapping',tradeoff='fixture',refs=[])
                       for n in manifest['images']})
        key=send(key=uid(),render=long_dir,edition='long')['id']
        mark=dict(x=.6,y=.3,w=.1,h=.2,kind='keep',feedback='test')
        denied('cross-page mark',lambda:submit(key,'revise',mark=dict(mark,x=.45)),'跨页')
        denied('chat partial cannot finalize',lambda:a.review('submit',key,'--channel','chat',
                                                         '--intent','finalize','--select','1'))
        rev=submit(key,'finalize',mark=mark)
        claim=uid()
        reply=handle()
        rect=reply['choices'][2]['marks'][0]['pageRect']
        assert rect['page']==6 and abs(rect['x']-.2)<1e-6
        assert handle('publish-v2')['path']==str(long_file)
        notes_change(long_file,deck,long_dir)
        print('PASS actual 21-slide whole-deck delivery with resolved page 6, 11 contact sheets')
    print('PASS no real or legacy inbox used')

if __name__=='__main__':
    parser=ArgumentParser()
    parser.add_argument('sample',type=Path)
    parser.add_argument('--desktop',type=Path,default=a.REVIEW.parent)
    parser.add_argument('--scripts',type=Path,default=r.SCRIPTS)
    parser.add_argument('--powerpoint',action='store_true')
    args=parser.parse_args()
    a.REVIEW=args.desktop.resolve()/'review.py'
    a.SCRIPTS=r.SCRIPTS=args.scripts.resolve()
    with tempfile.TemporaryDirectory(dir=a.ROOT) as tmp:
        run(Path(tmp),args.sample.resolve(),args.powerpoint)
