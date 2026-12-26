"""PPT Master draft and Design Atlas review handoff. Run from the original project."""
import argparse, json, subprocess, sys, os, uuid, re, msvcrt
from contextlib import contextmanager
from pathlib import Path
from render import ROOT, SCRIPTS, read, sha, verified, assemble, receipt_hash, slide_count
BRIDGE=ROOT.parents[1]/'desktop/bridge.py'
REVIEW=BRIDGE.with_name('review.py')

def need(condition,msg):
    if not condition:
        raise ValueError(msg)

def bridge(*args):
    r=subprocess.run([sys.executable,'-B','-X','utf8',BRIDGE,*args],capture_output=True,
                     encoding='utf-8',timeout=60)
    need(r.returncode==0,r.stderr or r.stdout)
    return json.loads(r.stdout)

def write(path,obj):
    tmp=path.with_name(uuid.uuid4().hex+'.tmp')
    try:
        tmp.write_text(json.dumps(obj,ensure_ascii=False,indent=2),encoding='utf-8')
        tmp.replace(path)
    finally:
        tmp.unlink(missing_ok=True)

def checked(deck,folder):
    need(folder.parent==deck/'validation/atlas','预览与当前项目不符')
    data=read(folder/'render.json')
    doc,digest=verified(deck,data.get('native'))
    need(digest==data['draft'],'渲染后的草稿已变化')
    need(1<=len(data['images'])<=12,'预览数量不符')
    for name,h in data['images'].items():
        need(Path(name).name==name and (folder/name).resolve().parent==folder and sha(folder/name)==h,
             '预览已变化')
    if data.get('schema')==2:
        need(data['count']==slide_count(doc),'PPT 页数已变化')
        need(receipt_hash(deck,folder,data.get('native'),digest)==data['receipt'],'质检回执已变化')
        actual=assemble(folder,data['count'],*data['size'],False)
        need(all(list(actual[k])==list(data[k]) and actual[k]==data[k] for k in actual),
             '单页预览、页序或拼图位置已变化')
    return data,doc

def send(deck,state,a):
    folder=a.render.resolve()
    data,_=checked(deck,folder)
    images=[folder/n for n in data['images']]
    if state.exists():
        prev=read(state)
        need(a.parent and a.revision and prev['id']==a.parent,'已有送稿，请按最近轮次和修订号回稿')
        link=['--parent',a.parent,'--revision',a.revision]
    else:
        need(a.project and not a.parent and not a.revision,'首次送稿需要项目名')
        link=['--project',a.project]
    # An interrupted submission must be reconciled before retrying.
    pending=state.with_suffix('.pending')
    with pending.open('x',encoding='utf-8') as fp:
        json.dump(data,fp)
    try:
        result=bridge('send',*link,'--edition',a.edition,'--notes',a.notes,*images)
    except json.JSONDecodeError:
        # A truncated response is not proof that delivery failed.
        raise
    except ValueError:
        pending.unlink()
        raise
    need(result.get('status')=='ready' and result.get('linked') and result.get('annotated')
         and result.get('count')==len(images),'送稿状态不明确，核对收件箱后再操作')
    write(state,dict(id=result['id'],folder=folder.name,render=data,edition=a.edition))
    pending.unlink()
    return result

def process(deck,state,a):
    if a.action=='send':
        return send(deck,state,a)
    record=read(state)
    need(not state.with_suffix('.pending').exists() and record['id']==a.id,'轮次不匹配或有待核对的请求')
    reply=bridge('receive',a.id,'--revision',a.revision)
    need(reply.get('status')=='received' and reply['id']==a.id and reply['revision']==a.revision
         and reply['edition']==record['edition'],'未领取到指定轮次')
    expected=record['render']
    need([c['hash'].lower() for c in reply['choices']]==list(expected['images'].values()),'选稿图片不符')
    if a.action=='receive':
        return reply
    need(reply['intent']=='finalize' and all(c['decision']=='keep' for c in reply['choices']),
         '整份导出要求本轮明确确认定稿并选定全部预览，部分选中时先核对范围')
    data,doc=checked(deck,(state.parent/record['folder']).resolve())
    need(data==expected,'已送审的草稿或预览已变更')
    if record.get('delivered'):
        dest=deck/record['delivered']
    elif data.get('native'):
        dest=doc
    else:
        before=set((deck/'exports').glob('*.pptx'))
        subprocess.run([sys.executable,'-B','-X','utf8',SCRIPTS/'svg_to_pptx.py',deck,'--publish-draft'],
                       check=True,timeout=180,stdout=sys.stderr)
        matches=[p for p in set((deck/'exports').glob('*.pptx'))-before if sha(p)==data['draft']]
        need(len(matches)==1,'未找到唯一的同版成品，请核对 exports')
        dest=matches[0]
    need(sha(dest)==expected['draft'],'成品与送审草稿不一致')
    record['delivered']=str(dest.relative_to(deck))
    write(state,record)
    return dict(status='finalized',path=str(dest),sha256=expected['draft'])

def review(*args):
    r=subprocess.run([sys.executable,'-B','-X','utf8',REVIEW,*args],capture_output=True,
                     encoding='utf-8',timeout=60)
    need(r.returncode==0,r.stderr or r.stdout)
    return json.loads(r.stdout)

def identifier(value):
    need(isinstance(value,str) and re.fullmatch('[a-f0-9]{32}',value),'无效的轮次、修订或执行编号')
    return value

@contextmanager
def deck_lock(folder):
    # A process exit releases this local interlock. It never locks the shared review DB.
    with (folder/'handoff.lock').open('a+b') as stream:
        stream.seek(0)
        try:
            msvcrt.locking(stream.fileno(),msvcrt.LK_NBLCK,1)
        except OSError:
            raise ValueError('本项目正处理另一项交接，结束后再核对结果') from None
        try:
            yield
        finally:
            stream.seek(0)
            msvcrt.locking(stream.fileno(),msvcrt.LK_UNLCK,1)

def original_session(data):
    need(data.get('schema')==2,'请在原对话重新渲染并核对版本，旧稿仍可走原有流程')
    thread=os.environ.get('CODEX_THREAD_ID')
    need(thread and data.get('thread')==str(uuid.UUID(thread)),'请在生成该预览的原项目对话处理')

def output(deck,path,expected):
    path=path.resolve()
    need(path.parent==deck/'exports' and path.suffix.lower()=='.pptx' and sha(path)==expected,
         '只接受原项目 exports 中与本版完全一致的 PPTX')
    return dict(status='finalized',path=str(path),sha256=expected)

def inspect_local(deck,base,a):
    folder=a.render.resolve()
    data,doc=checked(deck,folder)
    original_session(data)
    digest=data['draft']
    links=[p.stem for p in (base/'requests').glob('*.json') if read(p)['render']['draft']==digest]
    if (base/'latest.json').exists():
        old=read(base/'latest.json')
        if old['render']['draft']==digest:
            links.append(old['id'])
    if a.action=='inspect':
        return dict(status='verified',path=str(doc),sha256=digest,count=data['count'],
                    render=str(folder),requests=links,native=bool(data.get('native')))
    # There is no trusted chat API here. Only verify an already generated file.
    need(not links and not (base/'latest.pending').exists(),'已有关联或未核清的送稿，请沿用对应决定')
    result=output(deck,a.file,digest)
    result.update(status='recorded',channel='chat',scope='whole-deck',count=data['count'])
    path=folder/'local-delivery.json'
    if path.exists():
        need(read(path)==result,'此版本已有不同的交付记录，请核对')
    else:
        write(path,result)
    return result

def send_v2(deck,base,a):
    key=identifier(a.key)
    rec=base/'requests'/f'{key}.json'
    folder=a.render.resolve()
    data,_=checked(deck,folder)
    original_session(data)
    links=[]
    if a.parent or a.revision or a.claim:
        parent=identifier(a.parent)
        prev=read(rec.with_name(parent+'.json'))
        need(prev.get('ready') and prev['project']==a.project,'请核对父轮项目及送稿结果')
        links=['--parent',parent,'--revision',identifier(a.revision),'--claim',identifier(a.claim)]
    if a.work:
        links+=['--work',identifier(a.work)]
    meta=dict(id=key,folder=folder.name,render=data,project=a.project,edition=a.edition,
              question=a.question,parent=a.parent,parentRevision=a.revision,work=a.work,notes=sha(a.notes))
    rec.parent.mkdir(exist_ok=True)
    if rec.exists():
        saved=read(rec)
        need(all(saved[k]==v for k,v in meta.items()),'同一个请求编号不能用于不同稿件或问题')
    else:
        # Persist the caller's idempotency key before crossing the process boundary.
        write(rec,dict(meta,ready=False))
    manifest=folder/'deck-manifest.json'
    write(manifest,dict(source='ppt',artifact=data['draft'],pages=data['pages']))
    result=review('send','--key',key,'--project',a.project,'--edition',a.edition,
                  '--question',a.question,'--kind','deck','--notes',a.notes,
                  '--manifest',manifest,*links,*(folder/n for n in data['images']))
    need(result.get('status')=='ready' and result.get('id')==key and result.get('linked')
         and result.get('annotated') and result.get('count')==len(data['images']),
         '送稿结果待核实，请使用同一请求编号恢复，切勿换编号重发')
    write(rec,dict(meta,ready=True,workId=result['work']))
    return result

def export_once(deck,requests,data,doc,a):
    # Record the pre-existing files first. A lost response must not duplicate an export.
    marker=requests/f'{a.id}.{a.revision}.pending'
    if data.get('native'):
        return doc
    if marker.exists():
        before=read(marker)['before']
    else:
        before=[p.name for p in (deck/'exports').glob('*.pptx')]
        write(marker,dict(before=before))
        subprocess.run([sys.executable,'-B','-X','utf8',SCRIPTS/'svg_to_pptx.py',deck,'--publish-draft'],
                       check=True,timeout=180,stdout=sys.stderr)
    matches=[p for p in (deck/'exports').glob('*.pptx')
             if p.name not in before and not p.is_symlink() and sha(p)==data['draft']]
    need(len(matches)==1,'文件生成结果待核实，未重复导出。核对后用 --file 指定原成品')
    return matches[0]

def handle_v2(deck,base,a):
    key,rev,claim=map(identifier,(a.id,a.revision,a.claim))
    requests=base/'requests'
    record=read(requests/f'{key}.json')
    need(record['id']==key and record['ready'],'送稿记录未核清，请用同一请求编号恢复')
    folder=(base/record['folder']).resolve()
    data,doc=checked(deck,folder)
    original_session(data)
    need(data==record['render'],'本版映射或草稿已改变，请重新确认')
    where=[key,'--revision',rev,'--claim',claim]
    state=review('status',key)
    need(state['revision']==rev and not state.get('conflict'),'已撤回、改选或出现冲突，暂停原操作')
    final=requests/f'{key}.{rev}.delivered'
    if a.action=='publish-v2' and state['phase']=='delivered' and final.exists():
        saved=read(final)
        need(saved['claim']==claim,'此修订已有其他执行者')
        result=output(deck,Path(saved['path']),data['draft'])
        need(not a.file or a.file.resolve()==Path(result['path']),'同一决定已经交付其他文件')
        review('finish',*where,'--outcome','delivered','--file',result['path'])
        (requests/f'{key}.{rev}.pending').unlink(missing_ok=True)
        return result
    reply=review('receive',*where)
    need(reply['status']=='received' and reply['id']==key and reply['revision']==rev
         and reply['claim']==claim and reply['source']=='ppt' and reply['artifact']==data['draft']
         and reply['project']==record['project'] and reply['edition']==record['edition']
         and [c['hash'].lower() for c in reply['choices']]==list(data['images'].values()),
         '原对话、提交版本或预览校验未通过')
    if a.action=='receive-v2':
        review('start',*where)
        return reply
    need(reply['intent']=='finalize' and all(c['decision']=='keep' for c in reply['choices'])
         and not any(m['kind']=='change' for c in reply['choices'] for m in c['marks']),
         '整份定稿须明确确认全稿且无待改区域')
    need(state['channel']=='atlas' or a.file is not None,
         '聊天决定仅由原会话核对。请用 --file 登记已经明确确认并交付的同版文件')
    review('start',*where)
    dest=a.file or export_once(deck,requests,data,doc,a)
    result=output(deck,dest,data['draft'])
    need(checked(deck,folder)[0]==data,'导出期间送审版本已变化，未登记交付')
    # A durable candidate is not authorization. The current claim must still win.
    write(final,dict(result,claim=claim))
    review('finish',*where,'--outcome','delivered','--file',result['path'])
    (requests/f'{key}.{rev}.pending').unlink(missing_ok=True)
    return result

def modern(deck,a):
    base=deck/'validation/atlas'
    need(base.resolve()==base and (base/'requests').resolve()==base/'requests','项目校验目录不可重定向')
    if a.action=='inspect':
        return inspect_local(deck,base,a)
    with deck_lock(base):
        if a.action=='record-local':
            return inspect_local(deck,base,a)
        if a.action=='review':
            return send_v2(deck,base,a)
        return handle_v2(deck,base,a)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('deck',type=Path)
    sub=p.add_subparsers(dest='action',required=True)
    s=sub.add_parser('send')
    s.add_argument('render',type=Path)
    s.add_argument('--notes',required=True,type=Path)
    s.add_argument('--edition',required=True)
    link=s.add_mutually_exclusive_group(required=True)
    link.add_argument('--project')
    link.add_argument('--parent')
    s.add_argument('--revision')
    for name in ['receive','publish']:
        cmd=sub.add_parser(name)
        cmd.add_argument('id')
        cmd.add_argument('--revision',required=True)
    for name in ('inspect','record-local'):
        cmd=sub.add_parser(name)
        cmd.add_argument('render',type=Path)
        if name=='record-local':
            cmd.add_argument('--file',type=Path,required=True)
    cmd=sub.add_parser('review')
    cmd.add_argument('render',type=Path)
    cmd.add_argument('--notes',type=Path,required=True)
    for flag in ['key','project','edition','question','parent','revision','claim','work']:
        cmd.add_argument('--'+flag,required=flag in ['key','project','edition','question'])
    for name in ['receive-v2','publish-v2']:
        cmd=sub.add_parser(name)
        cmd.add_argument('id')
        cmd.add_argument('--revision',required=True)
        cmd.add_argument('--claim',required=True)
        if name=='publish-v2':
            cmd.add_argument('--file',type=Path)
    a=p.parse_args()
    deck=a.deck.resolve()
    if a.action in ['send','receive','publish']:
        result=process(deck,deck/'validation/atlas/latest.json',a)
    else:
        result=modern(deck,a)
    print(json.dumps(result,ensure_ascii=False))
if __name__=='__main__':
    try:
        main()
    except (OSError,ValueError,TypeError,KeyError,subprocess.SubprocessError) as e:
        sys.exit(str(e))
