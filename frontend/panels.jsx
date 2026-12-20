import { useEffect, useState } from 'react'
import { engineAdvice, rtcModes } from './model.mjs'
import {
  Button,
  Dialog,
  DialogSurface,
  DialogBody,
  DialogTitle,
  DialogContent,
  DialogActions,
  Field,
  Input,
  Textarea,
  Select,
  Switch,
  MessageBar,
  MessageBarBody,
  Body1Strong,
  Text,
  Caption1,
  Divider,
  Badge,
  Spinner,
  Card,
} from '@fluentui/react-components'
import {
  Dismiss20Regular,
  Layer20Regular,
  ArrowUpload20Regular,
  Edit20Regular,
  Delete20Regular,
} from '@fluentui/react-icons'

export function Panels({ panel, db, busy, error, show, act, probes, importFile, run, rpc, setDB }) {
  const { kind, item: p } = panel
  const [name, setName] = useState(kind === 'rename' ? p.group : kind === 'node' ? p.name || '' : '')
  const [link, setLink] = useState(''),
    [group, setGroup] = useState(p.group || '')
  const close = () => show(null)
  const [options,setOptions] = useState(db.networkOptions)
  const [progress, setProgress] = useState('')
  useEffect(() => {
    if (!busy || kind !== 'xray') return
    const timer = setInterval(() => rpc('xrayProgress').then((r) => setProgress(r.progress), () => {}), 500)
    return () => clearInterval(timer)
  }, [busy, kind])
  const [reference, setReference] = useState('')
  const [release, setRelease] = useState(null)
  const [snapshots, setSnapshots] = useState(null)
  const [loadError, setLoadError] = useState('')
  useEffect(() => {
    if (kind !== 'snapshots') return
    let active = true
    rpc('snapshots', { id: p.id }).then(
      (result) => { if (active) setSnapshots(result.items) },
      (e) => { if (active) setLoadError(e.message) },
    )
    return () => { active = false }
  }, [kind, p.id])
  let title, confirm, content, onSave
  const danger = ['recover', 'terminate'].includes(kind) || kind === 'removeNode' || kind === 'trash' || kind === 'ungroup'
  switch (kind) {
    case 'monitor':
      title = '网络检测'
      confirm = '保存设置'
      onSave = () => act('configureNetwork',{settings:options})
      content = <>
        <Body1Strong>环境出口与隐私</Body1Strong>
        <Switch label="打开环境时检测出口 IP" checked={options.enabled}
          onChange={(_,d)=>setOptions({...options,enabled:d.checked})}/>
        <Caption1>浏览器通过 ipify 分别查询 IPv4 和 IPv6。出口变动会弹窗，重复出口会在工作台提醒。只加密保留各地址族最近一次成功记录。</Caption1>
        <Switch disabled={!options.enabled} label="检测 DNS 解析路径" checked={options.dns}
          onChange={(_,d)=>setOptions({...options,dns:d.checked})}/>
        <Caption1>向 dnsleak.dev 发起一次性查询，检测服务可看到出口和 DNS 解析器。</Caption1>
        <Switch disabled={!options.enabled} label="检测 WebRTC 地址暴露" checked={options.rtc}
          onChange={(_,d)=>setOptions({...options,rtc:d.checked})}/>
        <Caption1>通过 Google STUN 收集候选地址，可能暴露本机网络地址。无需摄像头或麦克风权限。</Caption1>
        <Divider />
        <Field label="节点定时健康检查">
          <Select name="healthInterval" value={options.interval} onChange={(_,d)=>setOptions({...options,interval:Number(d.value)})}>
            <option value="0">关闭</option>
            {[5,15,30,60,120].map(n=><option key={n} value={n}>每 {n} 分钟</option>)}
          </Select>
        </Field>
        <Caption1>工作台打开时，逐个通过已保存的节点访问 Cloudflare，失败时尝试 Google。不会切换环境代理。每个节点保留最近 10 次结果。</Caption1>
        {db.health.lastHealth && <Text>上次检查 · {db.health.lastHealth}</Text>}
        {db.health.checking ? <Spinner size="tiny" label="正在检查节点"/> : db.health.next && <Caption1>下次检查 · {db.health.next}</Caption1>}
        <Button type="button" disabled={busy} onClick={()=>show('forgetNetwork')}>清除出口 IP 记录</Button>
      </>
      break
    case 'forgetNetwork':
      title = '清除出口 IP 记录'
      confirm = '确认清除'
      content = '清除所有环境的出口对比记录，下次成功检测将重新建立基准。已有备份可能保留旧记录。'
      onSave = () => act('clearNetwork')
      break
    case 'network': {
      title = '网络详情 · '+p.name
      const live = db.live.includes(p.id), status = db.reports[p.id], r = status?.sample
      const before = status?.previous || db.exits[p.id]
      const options = db.networkOptions
      const route = db.nodes.find(n=>n.id===p.proxy)?.name || (p.network==='system' ? '跟随系统' : '直连')
      content = <>
        <Caption1>连接方式 · {route}</Caption1>
        {live && <Caption1>启动时图形状态 · {db.gpuStates?.[p.id] || '无内核报告，可打开内核实测'}</Caption1>}
        {status?.turn && <Card appearance="outline">
          <Body1Strong>网页 TURN / UDP · 已发 {status.turn.sent} 包，已收 {status.turn.received} 包</Body1Strong>
          <Caption1>仅统计本次运行的中继桥接，包含协商报文。收发记录不能证明通话已建立。</Caption1>
        </Card>}
        {status?.warning && <MessageBar intent="warning"><MessageBarBody>{status.warning}</MessageBarBody></MessageBar>}
        <div className="between">
          <Body1Strong>{live ? '本次浏览器检测' : '环境已关闭'}</Body1Strong>
          {live && options.enabled && <Button type="button" appearance="primary" disabled={busy||status?.pending}
            onClick={()=>run(async()=>{await rpc('checkNetwork',{id:p.id})})}>重新检测</Button>}
        </div>
        {status?.pending && <Spinner size="tiny" label={r?.dns==='pending'?'正在检测 DNS…':'正在检测网络…'}/>}
        {live && !r && !status?.pending && <Text>本次没有检测记录。启用启动检测后请重新打开环境。</Text>}
        {r && <>
          <Card appearance="outline">
            <Body1Strong>IPv4 · {r.v4 || '未获取'}</Body1Strong>
            <Body1Strong>IPv6 · {r.v6 || '未获取'}</Body1Strong>
            <Caption1>{r.time} · {r.localV6 ? 'IPv6 与本机网卡地址相同，请核对路由。' : r.v6 ? '检测到 IPv6 出口，不能单凭可用性判断泄漏。' : '未取得 IPv6 结果，无法判断是否泄漏。'}</Caption1>
          </Card>
          {status.duplicates.length>0 && <Text>同时使用相同出口 · {status.duplicates.join('、')}</Text>}
          {status.historical.length>0 && <Text>历史出口相同 · {status.historical.join('、')}</Text>}
          <Divider>DNS 与 WebRTC</Divider>
          <Body1Strong>DNS · {({consistent:'本轮未观察到分流',split:'存在分流迹象',pending:'检测中',unknown:'无法判断'})[r.dns] || (options.dns?'未完成':'未开启')}</Body1Strong>
          {r.dns && <Caption1>有效查询 {r.lookups} / {r.requested} · {r.resolvers.join('、') || '没有解析器记录'}{r.dnsOverlap?' · 与系统 DNS 重合，请核对。':''}{r.clientSubnet?' · 解析器发送了与客户端匹配的网段。':''}</Caption1>}
          <Body1Strong>WebRTC · {rtcModes[r.rtcMode]} · {r.rtc==='off'?'按策略跳过':r.rtc==='relay'?'需网站提供中继，已跳过 STUN':r.rtcMismatch?'发现其他地址':r.candidates.length?'已观察到出口地址':r.rtc==='mdns'?'仅发现 mDNS 名称':r.rtc==='complete'?'未观察到明文地址':r.rtc||options.rtc?'无法判断':'未开启'}</Body1Strong>
          {r.rtc && !['relay','off'].includes(r.rtc) && <Caption1>{r.candidates.join('、') || '未采集到明文候选地址'}{r.rtc==='unknown'?' · 采集未完成':''}</Caption1>}
          {r.udp && <>
            <Body1Strong>节点 UDP · {({pending:'探测中',unsupported:'HTTP 节点不支持',observed:'已收到回复，缺少同族网页出口',same:'与网页出口相同',different:'与网页出口不同',unknown:'未验证'})[r.udp]} {r.udpIp}</Body1Strong>
            <Caption1>单独通过 Xray 向 Google STUN 发包，不能据此判断网页通话的传输路径。</Caption1>
          </>}
          <Caption1>共享解析器、双栈和多出口均可能造成差异。提示仅用于核对，本次检测不能证明所有流量都经过代理。</Caption1>
        </>}
        <Divider>上次成功记录</Divider>
        {before?.v4 && <Text>IPv4 · {before.v4} · {before.time4}</Text>}
        {before?.v6 && <Text>IPv6 · {before.v6} · {before.time6}</Text>}
        {!before?.v4&&!before?.v6 && <Caption1>暂无可比较的出口记录。</Caption1>}
        <Button type="button" onClick={()=>show('monitor')}>网络检测设置</Button>
      </>
      break
    }
    case 'xray':
      title = 'Xray-core 管理'
      content = <>
        <Body1Strong>{db.core}</Body1Strong>
        <Caption1 style={{overflowWrap:'anywhere'}}>{db.corePath || '首次使用代理前，请检查官方版本并安装。无需 v2rayN。'}</Caption1>
        <div className="line">
          <Button type="button" disabled={busy} appearance={release ? 'secondary' : 'primary'}
            onClick={() => run(async () => setRelease(await rpc('xrayLatest')))}>检查官方版本</Button>
          {db.corePath && <Button type="button" disabled={busy} onClick={() => act('xrayVerify')}>校验已装版本</Button>}
        </div>
        {release && <Card appearance="outline">
          <Body1Strong>官方稳定版 {release.version} · Windows x64 · {(release.bytes/1048576).toFixed(1)} MiB</Body1Strong>
          <Caption1 style={{overflowWrap:'anywhere'}}>SHA-256 · {release.sha}</Caption1>
          <Button type="button" disabled={busy} appearance="primary" onClick={() => act('xrayInstall', {key:release.version})}>
            {db.core === 'Xray '+release.version ? '重新安装' : db.corePath ? '更新并校验' : '安装并校验'}
          </Button>
        </Card>}
        {db.previousCore && <Button type="button" disabled={busy} onClick={() => act('xrayRollback', {key:db.previousCore})}>回退到 {db.previousCore}</Button>}
        {busy && <Spinner size="small" label={progress || '正在校验…'} />}
        <Divider />
        <Text>从 XTLS 官方 GitHub 获取版本，校验下载包和程序后切换。运行中的环境重启后生效。</Text>
        <Caption1>每个绑定代理的环境使用独立进程和端口。内核维护走工作台网络，不修改系统代理或路由。</Caption1>
      </>
      break
    case 'imports':
      title = '批量导入代理'
      confirm = '校验并导入'
      onSave = () => act('importNodes', { link })
      content = <>
        <Field label="节点分享链接" required>
          <Textarea name="links" required resize="vertical" rows={7} value={link} onChange={(_,d) => setLink(d.value)}
            placeholder="每行一条链接，或粘贴 Base64 订阅内容" />
        </Field>
        <Caption1>每次最多 200 条。逐条本地校验，跳过重复和无效条目。仅在本机加密保存。</Caption1>
      </>
      break
    case 'subscriptions':
      title = '代理订阅'
      confirm = '添加并导入'
      onSave = () => act('subscribe', {name,link})
      content = <>
        <Field label="名称" required><Input required maxLength={60} value={name} onChange={(_,d) => setName(d.value)}/></Field>
        <Field label="HTTPS 订阅地址" required><Input type="password" autoComplete="new-password" required placeholder="https://" value={link} onChange={(_,d) => setLink(d.value)}/></Field>
        <Caption1>通过本机网络直接读取公网 IPv4 订阅，会向服务商暴露本机出口。地址加密保存，仅手动刷新，每次最多 200 条。只新增节点，移除订阅不会删除已导入的节点。</Caption1>
        {db.subscriptions.map((sub) => <Card key={sub.id} appearance="outline">
          <Body1Strong>{sub.name}</Body1Strong><Caption1>上次刷新 · {sub.updated}</Caption1>
          <div className="line">
            <Button type="button" disabled={busy} onClick={() => act('syncSubscription',{id:sub.id})}>刷新</Button>
            <Button type="button" disabled={busy} onClick={() => show('unsubscribe',sub)}>移除订阅</Button>
          </div>
        </Card>)}
      </>
      break
    case 'unsubscribe':
      title = '移除订阅'
      confirm = '移除'
      onSave = () => act('unsubscribe',{id:p.id})
      content = '移除「'+p.name+'」的订阅地址？已导入的节点及其绑定不受影响。'
      break
    case 'history':
      title = '参数历史 · ' + p.name
      content = <>
        <Caption1>仅在本机保留最近 10 次已保存的设备与权限摘要。名称和 MAC 为调试模拟值，不修改系统或网页。</Caption1>
        {!p.history?.length && <Text>暂无记录。下次修改设备或权限后开始记录。</Text>}
        {p.history?.map((r,i) => <Card key={i} appearance="outline">
          <Body1Strong>{r.time}{r.seed ? ' · #' + r.seed : ''}</Body1Strong>
          {r.cpu && <Text>{[r.cpu==='本机'?'本机 CPU':r.cpu+' 线程',r.screen,r.ram && (r.ram==='本机'?'本机内存':r.ram+' GiB')].filter(Boolean).join(' · ')}</Text>}
          {r.deviceName && <Text>{r.deviceName} · {r.mac}</Text>}
          <Text>{[r.graphics,r.color,r.lang && '语言 '+r.lang,r.zone && '时区 '+r.zone,r.location && '位置 '+({ip:'基于 IP',block:'禁止',custom:'自定义'}[r.location] || r.location)].filter(Boolean).join(' · ')}</Text>
          {r.privacy && <Caption1>{r.privacy}</Caption1>}
        </Card>)}
      </>
      break
    case 'snapshots':
      title = '备份与恢复 · ' + p.name
      confirm = '立即备份'
      onSave = () => act('backup', { id: p.id })
      content = (
        <>
          <Body1Strong>浏览器资料 · 最近 3 份</Body1Strong>
          <Caption1>正常退出后{db.autoBackup ? '自动备份' : '不自动备份'}，可在「版本与数据」更改。快照包含浏览数据，使用当前 Windows 用户加密，仅可恢复到原环境。跳过部分缓存，环境配置另行保存。</Caption1>
          {db.notices[p.id] && <Text>{db.notices[p.id]}</Text>}
          {loadError ? <Text>{loadError}</Text> : !snapshots ? <Spinner size="small" /> :
            !snapshots.length ? <Text>暂无快照。首次使用请先启动并正常关闭环境。</Text> :
            snapshots.map((s) => (
              <div key={s.key} className="between">
                <div><Body1Strong>{s.time}</Body1Strong><br /><Caption1>{(s.bytes / 1048576).toFixed(2)} MB</Caption1></div>
                <Button type="button" size="small" data-a="restoreSnapshot" onClick={() => show('recover', { ...p, snapshot: s })}>恢复此版本</Button>
              </div>
            ))}
        </>
      )
      break
    case 'recover':
      title = '恢复浏览器资料'
      confirm = '确认恢复'
      onSave = () => act('recover', { id: p.id, key: p.snapshot.key })
      content = <Text>将「{p.name}」恢复至 {p.snapshot.time}。校验成功后，系统会先为现有资料创建快照，再替换资料目录。登录状态可能改变，内核和代理设置保持不变。</Text>
      break
    case 'terminate':
      title = '强制结束进程'
      confirm = '强制结束'
      onSave = () => act('terminate', { id: p.id, key: String(p.pid) })
      content = <Text>只结束「{p.name}」当前主进程（PID {p.pid}）。未保存内容可能丢失，本次不会自动备份。建议先尝试正常关闭。</Text>
      break
    case 'upgrade':
      title = '升级已绑定的 Chromix'
      confirm = '备份并升级'
      onSave = () => act('upgrade', { id: p.id, key: p.engine })
      content = <Text>将「{p.name}」从 {p.engine} 升级至 {db.fpKey}。先校验本机目标版本并备份已有资料。首次启动新版后，浏览器数据格式可能改变，不能直接降级。</Text>
      break
    case 'repair':
      title = '安装或修复 Chromix'
      confirm = '下载并校验'
      onSave = () => act('repair')
      content = <Text>通过工作台网络从 GitHub 下载 {db.fpKey}，校验安装包和核心文件后再替换。请先关闭 Chromix。现有内核目录会在本机改名保留，环境资料和版本绑定保持不变。</Text>
      break
    case 'about':
      title = 'Proxy Browser · 本地版 0.21'
      content = (
        <>
          <Caption1>关闭工作台后，Proxy Browser 会留在系统托盘。单击图标重新打开，右键可退出程序。</Caption1>
          <Button type="button" data-a="setup" disabled={busy} onClick={() => show('setup')}>
            打开初始化向导
          </Button>
          {db.recovery && <MessageBar intent="warning"><MessageBarBody>{db.recovery}</MessageBarBody></MessageBar>}
          <div className="between">
            <Body1Strong>退出时自动备份 · {db.autoBackup ? '已开启' : '已关闭'}</Body1Strong>
            <Button type="button" size="small" disabled={busy} onClick={() => act('autoBackup', { enabled: !db.autoBackup })}>
              {db.autoBackup ? '关闭自动备份' : '开启自动备份'}
            </Button>
          </div>
          <Caption1>每个环境保留最近 3 份加密快照。在环境菜单「备份与恢复」中查看。关闭自动备份会保留已有快照。</Caption1>
          <Divider />
          <Body1Strong>Chromix 内核维护 · {db.fpKey.split(' ')[1]}</Body1Strong>
          <div className="line">
            <Button type="button" size="small" disabled={busy} onClick={() => run(async () => setRelease(await rpc('chromix')))}>检查上游版本</Button>
            <Button type="button" size="small" disabled={busy} onClick={() => act('verify')}>校验文件</Button>
            <Button type="button" size="small" disabled={busy} onClick={() => show('repair')}>安装或修复</Button>
          </div>
          <Caption1>{release ? '上游 ' + release.latest + (release.newer ? ' 有新版本，请等待 Proxy Browser 审核并更新受信版本。' : '，未发现更高版本。') : '仅在主动检查时通过工作台网络访问 GitHub。安装只接受 Proxy Browser 固定版本和哈希，发布信息不会自动触发升级。'}</Caption1>
          <Divider />
          {db.profiles.filter((x) => db.upgrades.includes(x.id)).map((x) => (
            <div key={x.id} className="between">
              <Text>{x.name} · {x.engine}</Text>
              <Button type="button" size="small" disabled={busy || !!db.jobs[x.id] || !db.choices.some(c => c.key === db.fpKey)}
                onClick={() => show('upgrade', x)}>备份并升级</Button>
            </div>
          ))}
          <Body1Strong>环境与工作区</Body1Strong>
          <Text>{db.root}</Text>
          <Caption1>配置保存在当前 Windows 用户目录，回收站会保留浏览器资料。</Caption1>
          <Divider />
          <div className="between">
            <Body1Strong>内核更新提醒</Body1Strong>
            <Button
              type="button"
              size="small"
              disabled={busy}
              onClick={() => run(async () => setReference((await rpc('catalog')).version))}
            >
              {busy ? '正在查询…' : '查询 Google 稳定版'}
            </Button>
          </div>
          <Caption1>
            {reference
              ? '稳定版参考 ' + reference + '。'
              : '默认仅比较本机版本。点击查询将通过工作台网络访问 Google 官方版本清单。'}
            主版本对比无法确认具体安全补丁。
          </Caption1>
          {reference && !db.choices.some(c=>c.key==='CFT '+reference) &&
            <Button type="button" disabled={busy} onClick={()=>run(async()=>{
              const response=await rpc('install',{id:reference})
              setDB(d=>({...d,choices:response.choices}))
            })}>下载安装 Chrome for Testing {reference} · 约 210 MB</Button>}
          {db.choices.map((c) => (
            <div className="between" key={c.key}>
              <div>
                <Text>{c.title}</Text>{' '}
                <Caption1>
                  {c.version} · {c.pinned ? '固定版' : '系统更新'}
                </Caption1>
                {c.pinned && (
                  <div>
                    <Caption1>{engineAdvice(c, db.choices, reference)}</Caption1>
                  </div>
                )}
              </div>
              <Badge appearance="tint" color="brand">
                {db.profiles.filter((x) => x.engine === c.key).length} 个环境
              </Badge>
            </div>
          ))}
          <Caption1>数量含回收站。检查不会下载、安装或替换内核。</Caption1>
          <Divider />
          <div className="between">
            <Body1Strong>{db.core}</Body1Strong>
            <Button type="button" onClick={() => show('xray')}>管理 Xray-core</Button>
          </div>
        </>
      )
      break
    case 'groups':
      title = '分组管理'
      confirm = '新建分组'
      onSave = () => act('group', { name })
      content = (
        <>
          <Field label="分组名称" required>
            <Input
              name="name"
              required
              maxLength={32}
              value={name}
              placeholder="输入新的分组名称"
              onChange={(_, d) => setName(d.value)}
            />
          </Field>
          {db.groups.length > 0 && <Divider>已有分组</Divider>}
          {db.groups.map((g) => (
            <div key={g} className="between">
              <Text>{g}</Text>
              <div className="line">
                <Button
                  appearance="subtle"
                  icon={<Edit20Regular />}
                  onClick={() => show('rename', { group: g })}
                >
                  改名
                </Button>
                <Button
                  appearance="subtle"
                  icon={<Delete20Regular />}
                  onClick={() => show('ungroup', { group: g })}
                >
                  解散
                </Button>
              </div>
            </div>
          ))}
        </>
      )
      break
    case 'rename':
      title = '编辑分组'
      confirm = '保存'
      onSave = () => act('group', { name, group: p.group })
      content = (
        <Field label="分组名称" required>
          <Input name="name" maxLength={32} value={name} required onChange={(_, d) => setName(d.value)} />
        </Field>
      )
      break
    case 'ungroup':
      title = '解散分组'
      confirm = '解散'
      onSave = () => act('ungroup', { group: p.group })
      content = '将「' + p.group + '」中的全部环境移至未分组，保留浏览数据。'
      break
    case 'move':
      title = '移动分组'
      confirm = '移动'
      onSave = () => act('move', { ids: p.ids, group })
      content = (
        <Field label="目标分组">
          <Select name="group" value={group} onChange={(e) => setGroup(e.target.value)}>
            <option value="">未分组</option>
            {db.groups.map((g) => (
              <option key={g}>{g}</option>
            ))}
          </Select>
        </Field>
      )
      break
    case 'trash':
      title = '移入回收站'
      confirm = title
      onSave = () => act('trash', { ids: p.ids })
      content = '将 ' + p.ids.length + ' 个环境移入回收站？浏览数据会保留，可随时恢复。'
      break
    case 'details':
      title = p.name
      content = (
        <>
          {[
            ['本地环境 ID', p.id],
            ['浏览器', p.engine],
            ['平台', p.platform],
            ['账号别名', p.alias],
            ['创建时间', p.created],
            ['最近打开', p.last],
            ['备注', p.note],
          ].map(([k, v]) => (
            <div className="detail" key={k}>
              <Caption1>{k}</Caption1>
              <Text>{v || '—'}</Text>
            </div>
          ))}
        </>
      )
      break
    case 'node':
      title = p.id ? '编辑代理' : '添加代理'
      confirm = '校验并保存'
      onSave = () => act('node', { name, link, id: p.id })
      content = (
        <>
          <Field label="代理名称">
            <Input
              name="name"
              maxLength={80}
              value={name}
              placeholder="留空使用节点名称或地址"
              onChange={(_, d) => setName(d.value)}
            />
          </Field>
          <Field
            label={p.id ? '更换节点链接' : '节点链接'}
            required={!p.id}
            hint={
              p.id ? '留空沿用原配置，已保存的链接不回显。' : '支持 VLESS、Trojan、VMess、Shadowsocks、HTTP、SOCKS5。'
            }
          >
            <Textarea
              rows={4}
              name="link"
              spellCheck={false}
              required={!p.id}
              value={link}
              maxLength={8192}
              placeholder="粘贴单条分享链接"
              onChange={(_, d) => setLink(d.value)}
            />
          </Field>
          <MessageBar>
            <MessageBarBody>保存时由 Xray 校验配置，不会访问远端服务器。</MessageBarBody>
          </MessageBar>
        </>
      )
      break
    case 'removeNode':
      title = '移除代理'
      confirm = '移除'
      onSave = () => act('removeNode', { id: p.id })
      content = '确定从代理列表移除「' + p.name + '」？'
      break
    case 'result': {
      const r = probes[p.id] || p.checks[0]
      title = '节点连通性'
      content = (
        <>
          <Body1Strong>{p.name}</Body1Strong>
          <MessageBar intent={r.ok ? 'success' : 'warning'}>
            <MessageBarBody>{r.detail}</MessageBarBody>
          </MessageBar>
          <Text>
            {r.checkedAt} · {r.target} {r.ok ? r.ms + ' ms' : ''}
          </Text>
          {!!p.checks?.length && <>
            <Divider>最近 {p.checks.length} 次 · {p.checks.filter((c) => c.ok).length} 次通过</Divider>
            {p.checks.map((c,i) => <Caption1 key={i}>{c.checkedAt} · {c.ok ? c.ms + ' ms' : c.detail}</Caption1>)}
          </>}
          <Caption1>耗时包含代理连接、TLS 握手与 HTTPS 响应，仅代表本次测试。</Caption1>
        </>
      )
      break
    }
    case 'bulk':
      title = '批量操作'
      content = (
        <>
          <Button icon={<Layer20Regular />} data-a="many" onClick={() => show('many')}>
            按名称批量新建
          </Button>
          <Button data-a="import" icon={<ArrowUpload20Regular />} onClick={importFile}>
            导入 Proxy Browser JSON 配置
          </Button>
          <Caption1>勾选列表中的环境后，可批量打开、关闭、移动分组、导出配置或移入回收站。</Caption1>
        </>
      )
      break
    case 'import':
      title = '导入为新环境'
      confirm = '确认导入'
      onSave = () => act('add', { items: p }, { view: 'env' })
      content = (
        <>
          <MessageBar intent="warning">
            <MessageBarBody>
              将新增 {p.length} 个环境。请核对启动页，仅导入可信配置。指纹环境会生成新指纹。
              {p.some((x) => x.geoAllow) && ' 其中包含始终允许网站读取指定位置的环境。'}
              {p.some((x) => x.geo === 'ip') && ' 启动时将向 ipwho.is 查询近似位置。'}
              {p.some(x=>x.launchOptions) && ' 配置包含启动参数，可能停用浏览器扩展或通知。'}
              {p.some(x=>x.probeUdp) && ' 部分环境开启了额外的 Google STUN 节点探测。'}
            </MessageBarBody>
          </MessageBar>
          {p.map((x, i) => (
            <Card key={i} appearance="outline" size="small">
              <Body1Strong>{x.name}</Body1Strong>
              <Text>
                {db.nodes.find((n) => n.id === x.proxy)?.name ||
                  (x.network === 'system' ? '跟随系统' : '直连')}
              </Text>
              <Caption1>{x.urls || '本地检测页'}</Caption1>
              {x.launchOptions && <Caption1>启动参数 · {x.launchOptions.split('\n').join('，')}</Caption1>}
              {x.verifyRoute && <Caption1>开启自动检测时，启动前会通过代理访问连通性检测服务。</Caption1>}
              {x.skipNetwork && <Caption1>此配置会暂停启动网络检测。</Caption1>}
              {x.portGuard && <Caption1>本地端口保护 · {x.portAllow?'例外 '+x.portAllow:'无例外'}</Caption1>}
            </Card>
          ))}
        </>
      )
      break
    case 'export':
      title = '导出配置'
      confirm = '导出 JSON'
      content =
        '将导出 ' +
        p.items.length +
        ' 个环境的名称、备注、网址、代理引用及浏览器设置。请检查敏感信息。文件不含代理凭据、Cookie、指纹种子或浏览历史。' +
        ' 本地设备名称和 MAC 不导出。' +
        (p.items.some(x=>x.launchOptions||x.portAllow) ? ' 文件包含设置的启动参数或端口例外。' : '') +
        (p.items.some((x) => x.geo === 'custom') ? ' 文件包含自定义位置的经纬度和精度。' : '')
      onSave = () => {
        const a = document.createElement('a')
        a.download = 'Proxy Browser-环境配置.json'
        a.href = URL.createObjectURL(new Blob([JSON.stringify(p, null, 2)], { type: 'application/json' }))
        a.click()
        setTimeout(() => URL.revokeObjectURL(a.href), 5000)
        close()
      }
      break
  }
  return (
    <Dialog
      open
      onOpenChange={(_, d) => {
        if (!d.open) close()
      }}
    >
      <DialogSurface className="popup" data-dialog={kind}>
        <form
          autoComplete="off"
          onSubmit={(e) => {
            e.preventDefault()
            if (!busy) onSave?.()
          }}
        >
          <DialogBody>
            <DialogTitle
              action={
                <Button
                  icon={<Dismiss20Regular />}
                  appearance="subtle"
                  aria-label="关闭"
                  disabled={busy}
                  onClick={close}
                />
              }
            >
              {title}
            </DialogTitle>
            <DialogContent className="popupBody">{content}</DialogContent>
            <DialogActions fluid>
              <div className="panelFooter">
                {error && (
                  <MessageBar intent="error">
                    <MessageBarBody>{error}</MessageBarBody>
                  </MessageBar>
                )}
                <div className="line">
                  <Button data-a="cancel" disabled={busy} onClick={close}>
                    {confirm ? '取消' : '关闭'}
                  </Button>
                  {confirm && (
                    <Button
                      type="submit"
                      appearance="primary"
                      className={danger ? 'destructive' : ''}
                      disabled={busy}
                      icon={busy ? <Spinner size="tiny" /> : null}
                    >
                      {confirm}
                    </Button>
                  )}
                </div>
              </div>
            </DialogActions>
          </DialogBody>
        </form>
      </DialogSurface>
    </Dialog>
  )
}
