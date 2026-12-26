# PPT 整份审阅

[桌面版交接](../../desktop/README.md#codex-端如何交接) · [按需选稿](../../DESIGN.md#按需看稿和确认)

这是 Windows 本机适配器。目录可以放在仓库的 integrations/ppt-master 或 .local/ppt-master-atlas。上两级目录须有 desktop/bridge.py 和 desktop/review.py。单独准备 Python 3.13、Pillow、pywin32、桌面 PowerPoint，以及兼容的 PPT Master 环境。上游目录为本目录下的 upstream/skills/ppt-master/scripts，需要其中的 pptx_delivery_check.py 支持 --receipt-out，svg_to_pptx.py 支持 --publish-draft。上游代码、样本、依赖包和个人技能不在此目录分发。运行时保留原工作目录，不要把上游、工作副本或验证数据提交进仓库。

## 先校验，再看需要哪种审阅

用同一原项目、原对话操作。$py 是相应 Python 环境，$adapter 是此目录，$deck 是独立项目绝对路径。新作先通过上游 quick-verify。原生编辑先核验 exports 中的编辑草稿，在 render 命令最后添加实际 PPTX 文件名。渲染使用后台 PowerPoint，输出目录即 $preview。检查全尺寸预览和质检结果。送审期间不要改动该目录的草稿与回执，未决定的部分在另一个副本独立校对。

```powershell
& $py -B -X utf8 "$adapter\render.py" $deck
& $py -B -X utf8 "$adapter\atlas.py" $deck inspect $preview
```

明确的改稿连续做。在聊天审阅且从未送审时，由持有真实用户消息的原会话核实整份同版批准、范围和版本。新作批准后才运行上游 --publish-draft。原生编辑使用原项目同版 exports 文件。用 record-local $preview --file $dest 登记已有成品，$dest 是 exports 里核对过的文件路径。脚本无法独立证明聊天授权。若已有送审记录，须先核对相应决定，不能从此入口绕过。

## 集中审阅

若要并排比较两个封面，按通用 options 选择方向。整份审阅时，下列变量使用实际项目名、版次、问题及逐图依据路径。每次初次发送生成一次 $key，保留在项目本机记录中，重试复用。超过十二页会拼图，原页、页序、拼图坐标、校验报告和源文件摘要一并核对。

```powershell
$key = [guid]::NewGuid().ToString('N')
& $py -B -X utf8 "$adapter\atlas.py" $deck review $preview --key $key --project $name --edition $edition --question $question --notes $notes
```

返回 ready 且已关联原对话、张数和依据正确才算写入本机。按 validation/atlas/requests 下对应记录找回该事项。聊天先答复则按桌面说明核对并登记到同一事项。$id 和 $rev 用真实编号和有效修订。为本次执行生成和保留独立的 $claim。领取成功后才按意见行动。

```powershell
$claim = [guid]::NewGuid().ToString('N')
& $py -B -X utf8 "$adapter\atlas.py" $deck receive-v2 $id --revision $rev --claim $claim
```

- 讨论、修改、探索均不交付整稿。只需回到聊天时用通用 finish --outcome done 登记。确需送回软件时，生成新 $key，在 review 追加 --parent $id --revision $rev --claim $claim，替代 finish。
- 只有整份同版明确批准才可调用 publish-v2 $id --revision $rev --claim $claim。聊天定稿必须由原会话核对并附加 --file $dest 登记已有同版文件。部分页批准、意见冲突、已撤回或源稿改变时暂停。新作生成后登记前中断，先对账，不能重复导出。批准只限本地。
- 旧稿保留 send、receive、publish，旧编号不混入新版流程。

## 隔离检查

按上述目录安装环境，测试还需 python-pptx。使用四页合成项目，四页均有备注，首页有非空可编辑文本，quick-verify 通过并已生成原尺寸预览。运行 test_flow.py $sample 验证旧稿，test_review_flow.py $sample 验证新版。后者追加 --powerpoint 会启动桌面 PowerPoint 后台渲染，覆盖原生编辑和 21 页拼图。可用 --scripts 指向兼容的上游 scripts 目录。测试在临时副本操作，不会请求真实会话。
