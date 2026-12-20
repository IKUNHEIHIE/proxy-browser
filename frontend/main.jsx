import brandIcon from '../assets/proxy-browser.svg'
import { useEffect, useRef, useState } from 'react'
import { createRoot } from 'react-dom/client'
import {
  FluentProvider,
  RendererProvider,
  createDOMRenderer,
  Button,
  Toolbar,
  ToolbarButton,
  Tooltip,
  Title1,
  Subtitle2,
  Body1Strong,
  Caption1,
  Text,
  Divider,
  Nav,
  NavItem,
  NavSectionHeader,
  CounterBadge,
  Badge,
  Tab,
  TabList,
  Card,
  SearchBox,
  Select,
  Spinner,
  MessageBar,
  MessageBarBody,
  Toaster,
  Toast,
  ToastTitle,
  useToastController,
  useId,
} from '@fluentui/react-components'
import {
  WindowMultiple24Regular,
  WindowMultiple24Filled,
  Globe24Regular,
  Globe24Filled,
  Folder20Regular,
  Settings20Regular,
  Add20Regular,
  ArrowSync20Regular,
  Layer20Regular,
  LockClosed20Regular,
  FolderArrowRight20Regular,
  Play20Regular,
  Stop20Regular,
  Delete20Regular,
  ArrowDownload20Regular,
  ArrowCounterclockwise20Regular,
  ChevronLeft20Regular,
  ChevronRight20Regular,
  GlobeShield48Color,
  ShieldTask20Regular,
  Dismiss20Regular,
  WindowApps20Regular,
  Options20Regular,
} from '@fluentui/react-icons'
import { tags, readConfig, exportConfig } from './model.mjs'
import { readAdapter, adapterProblem } from './gpu.mjs'
import { Records } from './records.jsx'
import { Panels } from './panels.jsx'
import { Editor } from './editor.jsx'
import { Setup } from './setup.jsx'

import { theme } from './theme.mjs'
const renderer = createDOMRenderer(document, {
  styleElementAttributes: { nonce: document.currentScript.nonce },
})
const key = location.hash.slice(1)
async function rpc(op, data = {}) {
  const response = await fetch('/rpc', {
    method: 'POST',
    headers: { 'X-Islet': key, 'Content-Type': 'application/json' },
    body: JSON.stringify({ op, ...data }),
  })
  if (!response.ok) throw Error('会话已失效，请重新打开 Proxy Browser。')
  const result = await response.json()
  if (result.error) throw Error(result.error)
  return result
}
const blank = { view: 'env', tab: 'all', q: '', group: '*', tag: '', page: 1, sort: '', reverse: false }
function Workspace() {
  const [db, setDB] = useState(null),
    [filters, setFilters] = useState(blank)
  const [panel, setPanel] = useState(null),
    [error, setError] = useState(''),
    [locating, setLocating] = useState(false),
    [busy, setBusy] = useState(false)
  const [probes, setProbes] = useState({}),
    [testing, setTesting] = useState(false),
    [selected, select] = useState([])
  const gate = useRef(false),
    seen = useRef({}),
    poll = useRef(0),
    file = useRef(null),
    toasterId = useId('islet')
  const { dispatchToast } = useToastController(toasterId)
  const { view, tab, q, group, tag, page, sort, reverse } = filters,
    env = view === 'env'
  function notify(text, intent = 'info') {
    dispatchToast(
      <Toast>
        <ToastTitle>{text}</ToastTitle>
      </Toast>,
      { intent, timeout: intent === 'error' || intent === 'warning' ? 7500 : 2600 },
    )
  }
  function filter(change, reset = false) {
    setFilters((prev) => ({ ...(reset ? blank : prev), page: 1, ...change }))
    select([])
  }
  function show(kind, item = {}) {
    if (gate.current) return
    setError('')
    setPanel(kind ? { kind, item } : null)
  }
  async function run(fn) {
    if (gate.current) return
    gate.current = true
    setBusy(true)
    setError('')
    try {
      await fn()
    } catch (e) {
      if (panel || !db) setError(e.message)
      else notify(e.message, 'error')
    } finally {
      gate.current = false
      setLocating(false)
      setBusy(false)
    }
  }
  const lastRevision = useRef(0)
  function report(state) {
    const warnings = Object.fromEntries(Object.entries(state.reports || {}).map(([id,r]) => [id,r.warning]))
    for (const [id, warning] of Object.entries(warnings)) {
      if (!warning || seen.current['network'+id] === warning) continue
      const name = state.profiles?.find((f)=>f.id===id)?.name || state.networkNames?.[id]
      notify((name || '网络检测')+' · '+warning,'warning')
    }
    const messages = { ...state.notices, recovery: state.recovery }
    for (const [id, message] of Object.entries(messages)) {
      if (!message || message === seen.current[id]) continue
      const name = state.profiles?.find((p) => p.id === id)?.name
      notify((name ? name + ' · ' : '') + message, /失败|异常|恢复。|损坏/.test(message) ? 'warning' : 'info')
    }
    seen.current = Object.assign(messages, Object.fromEntries(Object.entries(warnings).map(([id,w])=>['network'+id,w])))
  }
  async function refresh() {
    const state = await rpc('state')
    poll.current++
    report(state)
    lastRevision.current = state.health.checkRevision
    if (!db && state.setupNeeded) setPanel({ kind: 'setup' })
    setDB(state)
    setFilters((f) => ({
      ...f,
      group: f.group && !state.groups.includes(f.group) ? '*' : f.group,
      tag: state.profiles.some((p) => tags(p).includes(f.tag)) ? f.tag : '',
    }))
    select([])
  }
  function act(op, data = {}, after, follow) {
    return run(async () => {
      if (op === 'open' || op === 'extensions' || follow === 'open') {
        const ids = data.ids || [data.id]
        const hardware = follow === 'open' ? (data.profile?.gpuModel ? [data.profile] : []) : db.profiles.filter(
          (p) => ids.includes(p.id) && p.gpuModel && !db.live.includes(p.id),
        )
        if (hardware.length) {
          const adapter = await readAdapter()
          for (const p of hardware) {
            const reason = adapterProblem(
              adapter,
              db.gpuModels.find((m) => m.name === p.gpuModel),
            )
            if (reason)
              throw Error(
                p.name +
                  ' · 工作台 WebGPU 预检未通过，' +
                  reason +
                  '。请打开内核实测页核对，或切换渲染方式。',
              )
          }
        }
      }
      if (['open', 'inspect', 'extensions'].includes(op)) {
        const ids = data.ids || [data.id]
        setLocating(
          db.profiles.some(
            (p) => ids.includes(p.id) && !db.live.includes(p.id) && (p.ipLang || p.ipZone || p.geo === 'ip'),
          ),
        )
      }
      const result = await rpc(op, data)
      if (['node', 'removeNode'].includes(op)) setProbes((prev) => ({ ...prev, [data.id]: undefined }))
      setPanel(null)
      if (after) filter(after, true)
      if (follow === 'open' || follow === 'inspect') {
        try {
          if (!result.savedId) throw Error('未取得新环境编号。')
          const queued = await rpc(follow, {id:result.savedId})
          result.msg = '环境已创建 · ' + (queued.msg || '已提交启动任务')
        } catch(e) {
          result.msg = ''
          notify('已保存环境，未能启动。' + e.message, 'warning')
        }
      }
      try { await refresh() } catch(e) {
        notify('操作已保存，请刷新列表。' + e.message, 'warning')
        return
      }
      if (follow === 'again') setPanel({kind:'new',item:{},nonce:result.savedId})
      if(op==='add' && data.items) result.msg='已创建 '+data.items.length+' 个环境'
      if (result.msg)
        notify(result.msg, ['open', 'close', 'inspect', 'extensions'].includes(op) ? 'info' : 'success')
      if (result.warnings?.length) notify(result.warnings.join('。'), 'warning')
    })
  }
  useEffect(() => {
    run(refresh)
    const interval = setInterval(async () => {
      if (gate.current) return
      const at = ++poll.current
      try {
        let state = await rpc('live')
        if (lastRevision.current !== state.health.checkRevision) {
          state = {...state, nodes:(await rpc('state')).nodes}
        }
        if (at === poll.current && !gate.current) {
          lastRevision.current = state.health.checkRevision
          report(state)
          setDB((old) => {
            if (!old) return old
            const changed = Object.keys(state).some((k) => JSON.stringify(old[k]) !== JSON.stringify(state[k]))
            if (!changed) return old
            const profiles = old.profiles.map((p) => {
              const engine = old.upgrades.includes(p.id) && !state.upgrades.includes(p.id) ? old.fpKey : p.engine
              const last = state.last[p.id] ?? p.last
              return engine !== p.engine || last !== p.last ? { ...p, engine, last } : p
            })
            return { ...old, ...state, profiles }
          })
        }
      } catch {
        notify('本地工作空间连接中断，请重新打开 Proxy Browser。', 'error')
      }
    }, 2000)
    return () => clearInterval(interval)
  }, [])
  async function testNodes(ids) {
    if (testing || !ids.length) return
    const queue = ids.slice()
    setTesting(true)
    let passed = 0
    async function take() {
      while (queue.length) {
        const id = queue.shift()
        setProbes((p) => ({ ...p, [id]: { pending: true } }))
        let r
        try {
          r = await rpc('connect', { id })
        } catch (e) {
          r = { ok: false, detail: e.message }
        }
        if (r.ok) passed++
        setProbes((p) => ({ ...p, [id]: r }))
      }
    }
    try {
      await Promise.all([take(), take()])
      const {nodes} = await rpc('state')
      setDB((old) => ({...old,nodes}))
      setProbes({})
      notify('测试完成，' + passed + ' / ' + ids.length + ' 个节点通过。')
    } catch (e) {
      notify(e.message, 'error')
    } finally {
      setTesting(false)
    }
  }
  if (!db)
    return (
      <main className="loading">
        {error ? (
          <MessageBar intent="error">
            <MessageBarBody>{error}</MessageBarBody>
            <Button onClick={() => run(refresh)}>重试</Button>
          </MessageBar>
        ) : (
          <Spinner label="正在打开工作空间" />
        )}
      </main>
    )

  const active = db.profiles.filter((p) => !p.trash)
  const counts = new Map()
  for (const p of active) counts.set(p.group, (counts.get(p.group) || 0) + 1)
  const nodes = new Map(db.nodes.map((n) => [n.id, n]))
  const refs = new Map(db.nodes.map((n) => [n.id, []]))
  for (const p of db.profiles) refs.get(p.proxy)?.push(p)
  const used = db.nodes.filter((n) => refs.get(n.id).length).length
  const live = (p) => db.live.includes(p.id)
  const tabs = env
    ? [
        ['all', '全部环境', active.length],
        ['live', '运行中', db.live.length],
        ['trash', '回收站', db.profiles.length - active.length],
      ]
    : [
        ['all', '全部代理', db.nodes.length],
        ['used', '已绑定', used],
        ['free', '未绑定', db.nodes.length - used],
      ]
  const match = (values) => values.join(' ').toLowerCase().includes(q.trim().toLowerCase())
  const results = env
    ? db.profiles.filter(
        (p) =>
          p.trash === (tab === 'trash') &&
          (tab !== 'live' || live(p)) &&
          (group === '*' || p.group === group) &&
          (!tag || tags(p).includes(tag)) &&
          match([
            p.name,
            p.group,
            p.tags,
            p.note,
            p.platform,
            p.alias,
            p.number,
            p.id,
            p.engine,
            nodes.get(p.proxy)?.name,
          ]),
      )
    : db.nodes.filter(
        (n) =>
          (tab === 'all' || (tab === 'used') === !!refs.get(n.id).length) &&
          match([n.name, n.address, n.kind]),
      )
  if (sort)
    results.sort(
      (a, b) =>
        String(a[sort]).localeCompare(String(b[sort]), 'zh-CN', { numeric: true }) * (reverse ? -1 : 1),
    )
  const pages = Math.max(1, Math.ceil(results.length / 15)),
    current = Math.min(page, pages)
  const rows = results.slice((current - 1) * 15, current * 15),
    chosen = rows.filter((p) => selected.includes(p.id)),
    ids = chosen.map((p) => p.id)
  const empty = tab === 'all' && !q && !tag && group === '*' && !(env ? active : db.nodes).length
  const context = {
    db,
    show,
    panel,
    error,
    run,
    act,
    busy,
    rpc,
    setError,
    setDB,
    probes,
    testing,
    group,
    importFile: () => {
      setPanel(null)
      file.current.value = ''
      file.current.click()
    },
  }
  const navKey = env && group !== '*' ? 'group:' + group : view
  return (
    <div className="shell">
      <aside className="sidebar">
        <div className="brand">
          <img src={brandIcon} alt="" width="42" height="42" />
          <Title1>Proxy <span>Browser</span></Title1>
        </div>
        <Nav
          aria-label="工作空间"
          selectedValue={navKey}
          onNavItemSelect={(_, d) =>
            filter(d.value.startsWith('group:') ? { group: d.value.slice(6) } : { view: d.value }, true)
          }
        >
          <NavSectionHeader>工作空间</NavSectionHeader>
          <NavItem
            data-nav="env"
            value="env"
            icon={env ? <WindowMultiple24Filled /> : <WindowMultiple24Regular />}
          >
            环境管理
            <CounterBadge
              appearance="tint"
              color={env ? 'brand' : 'informative'}
              count={active.length}
              showZero
            />
          </NavItem>
          <NavItem data-nav="proxy" value="proxy" icon={!env ? <Globe24Filled /> : <Globe24Regular />}>
            代理管理
            <CounterBadge
              appearance="tint"
              color={!env ? 'brand' : 'informative'}
              count={db.nodes.length}
              showZero
            />
          </NavItem>
          <Divider />
          <div className="groupTitle">
            <NavSectionHeader>环境分组</NavSectionHeader>
            <Tooltip content="分组管理" relationship="label">
              <Button
                data-a="groups"
                appearance="subtle"
                size="small"
                icon={<Options20Regular />}
                onClick={() => show('groups')}
              />
            </Tooltip>
          </div>
          <div className="folders">
            {[...db.groups, ''].map((g, i) => (
              <NavItem
                key={g}
                value={'group:' + g}
                icon={<Folder20Regular className={'folder shade' + (g ? i % 4 : 4)} />}
              >
                <Text truncate wrap={false} title={g}>
                  {g || '未分组'}
                </Text>
                <Caption1>{counts.get(g) || 0}</Caption1>
              </NavItem>
            ))}
          </div>
          <Button
            appearance="transparent"
            className="addGroup"
            icon={<Add20Regular />}
            onClick={() => show('groups')}
          >
            新建分组
          </Button>
        </Nav>
        <div className="sidebarBottom">
          <div className="core">
            <Badge size="tiny" color={/^Xray [0-9]/.test(db.core) ? 'success' : 'danger'} />
            <Caption1>{db.core}</Caption1>
          </div>
          <Divider />
          <Button
            data-a="about"
            appearance="subtle"
            icon={<Settings20Regular />}
            onClick={() => show('about')}
          >
            版本与数据{db.recovery && <Badge color="warning">恢复提示</Badge>}<Caption1>v0.21</Caption1>
          </Button>
        </div>
      </aside>
      <main className="work">
        <header className="pageTop">
          <div className="line">
            <Title1 as="h1">{env ? '环境管理' : '代理管理'}</Title1>
            <Badge appearance="tint" size="large" color="brand" icon={<LockClosed20Regular />}>
              本地工作空间
            </Badge>
          </div>
          <div className="line actions">
            {env && <Button icon={<ShieldTask20Regular />} data-a="monitor" onClick={() => show('monitor')}>网络检测</Button>}
            {!env && <>
              <Button data-a="xray" appearance={db.corePath ? 'secondary' : 'primary'} onClick={() => show('xray')}>{db.corePath ? 'Xray 内核' : '安装 Xray'}</Button>
              <Button data-a="imports" onClick={() => show('imports')}>批量导入</Button>
              <Button data-a="subscriptions" onClick={() => show('subscriptions')}>订阅</Button>
            </>}
            {env ? (
              <Button icon={<Layer20Regular />} data-a="bulk" onClick={() => show('bulk')}>
                批量操作
              </Button>
            ) : (
              !!rows.length && (
                <Button
                  disabled={testing}
                  icon={<Play20Regular />}
                  onClick={() => testNodes(rows.map((n) => n.id))}
                >
                  {testing ? '测试中…' : '测试本页'}
                </Button>
              )
            )}
            <Button
              appearance="primary"
              icon={<Add20Regular />}
              data-a={env ? 'new' : 'node'}
              onClick={() => show(env ? 'new' : 'node')}
            >
              {env ? '新建环境' : '添加代理'}
            </Button>
          </div>
        </header>
        <Card className="workspaceCard" appearance="outline">
          <div className="tabs">
            <TabList
              selectedValue={tab}
              onTabSelect={(_, d) => filter({ view, tab: d.value }, true)}
              aria-label="列表状态"
            >
              {tabs.map(([v, label, count]) => (
                <Tab key={v} value={v} data-tab={v}>
                  {label}{' '}
                  <CounterBadge
                    appearance="tint"
                    color={tab === v ? 'brand' : 'informative'}
                    size="small"
                    count={count}
                    showZero
                  />
                </Tab>
              ))}
            </TabList>
            {locating ? (
              <Spinner size="tiny" label="正在提交启动任务" />
            ) : Object.keys(db.jobs).length ? (
              <Spinner size="tiny" label={Object.keys(db.jobs).length + ' 个任务处理中 · ' + db.live.length + ' 个环境运行中'} />
            ) : (
              <Caption1 className="runSummary">
                <Badge color={db.live.length ? 'success' : 'informative'} size="tiny" />
                {db.live.length} 个环境运行中
              </Caption1>
            )}
          </div>
          <div className="tools">
            <SearchBox
              id="keyword"
              aria-label="搜索"
              placeholder={env ? '搜索环境、编号、标签或备注' : '搜索代理、协议或地址'}
              value={q}
              onChange={(_, d) => filter({ q: d.value })}
            />
            {env ? (
              <>
                <Select
                  aria-label="筛选分组"
                  value={group}
                  onChange={(e) => filter({ group: e.target.value })}
                >
                  <option value="*">全部分组</option>
                  <option value="">未分组</option>
                  {db.groups.map((g) => (
                    <option key={g}>{g}</option>
                  ))}
                </Select>
                <Select aria-label="筛选标签" value={tag} onChange={(e) => filter({ tag: e.target.value })}>
                  <option value="">全部标签</option>
                  {[...new Set(db.profiles.flatMap(tags))].map((t) => (
                    <option key={t}>{t}</option>
                  ))}
                </Select>
              </>
            ) : (
              <Caption1 className="line">
                <ShieldTask20Regular />
                节点凭据由 Windows 当前用户加密保存
              </Caption1>
            )}
            <Tooltip content="刷新列表" relationship="label">
              <Button
                aria-label="刷新列表"
                icon={<ArrowSync20Regular />}
                disabled={busy}
                onClick={() =>
                  run(async () => {
                    await refresh()
                    notify('已刷新')
                  })
                }
              />
            </Tooltip>
          </div>
          {!!ids.length && (
            <Toolbar className="batch" aria-label="批量操作">
              <Body1Strong>已选 {ids.length} 项</Body1Strong>
              {tab === 'trash' ? (
                <ToolbarButton
                  icon={<ArrowCounterclockwise20Regular />}
                  onClick={() => act('restore', { ids })}
                >
                  恢复
                </ToolbarButton>
              ) : (
                <>
                  <ToolbarButton icon={<Play20Regular />} onClick={() => act('open', { ids })}>
                    打开
                  </ToolbarButton>
                  <ToolbarButton icon={<Stop20Regular />} onClick={() => act('close', { ids })}>
                    关闭
                  </ToolbarButton>
                  <ToolbarButton icon={<FolderArrowRight20Regular />} onClick={() => show('move', { ids })}>
                    移动分组
                  </ToolbarButton>
                  <ToolbarButton
                    data-a="export"
                    icon={<ArrowDownload20Regular />}
                    onClick={() => show('export', exportConfig(chosen, db))}
                  >
                    导出配置
                  </ToolbarButton>
                  <ToolbarButton icon={<Delete20Regular />} onClick={() => show('trash', { ids })}>
                    移入回收站
                  </ToolbarButton>
                </>
              )}
              <ToolbarButton aria-label="清空选择" icon={<Dismiss20Regular />} onClick={() => select([])} />
            </Toolbar>
          )}
          <div className="scrollTable">
            <Records
              {...context}
              {...{ rows, env, ids, select, live, nodes, refs, testNodes, sort, reverse }}
              sortBy={(s) => filter({ sort: s, reverse: sort === s && !reverse })}
            />
            {!rows.length && (
              <div className="empty">
                <GlobeShield48Color />
                <Subtitle2 as="h2">
                  {empty
                    ? env
                      ? '创建第一个环境'
                      : '添加第一个代理'
                    : tab === 'trash' && !q
                      ? '回收站为空'
                      : '暂无匹配结果'}
                </Subtitle2>
                <Text>
                  {empty
                    ? env
                      ? '每个环境独立保存 Cookie、书签和网站数据。'
                      : !db.corePath ? '首次使用代理，请先安装独立的 Xray-core。' : '支持 VLESS、Trojan、VMess、Shadowsocks、HTTP 和 SOCKS5。'
                    : '可切换列表或调整筛选条件。'}
                </Text>
                <Button
                  icon={empty ? <Add20Regular /> : <WindowApps20Regular />}
                  appearance={empty ? 'primary' : 'secondary'}
                  onClick={() => (empty ? show(env ? 'new' : !db.corePath ? 'xray' : 'node') : filter({ view }, true))}
                >
                  {empty ? (env ? '新建环境' : !db.corePath ? '安装 Xray' : '添加代理') : '查看全部'}
                </Button>
              </div>
            )}
          </div>
          <div className="foot">
            <Caption1>共 {results.length} 条记录</Caption1>
            <div className="line">
              <Button
                aria-label="上一页"
                size="small"
                appearance="subtle"
                icon={<ChevronLeft20Regular />}
                disabled={current <= 1}
                onClick={() => filter({ page: current - 1 })}
              />
              <Text>
                {current} / {pages}
              </Text>
              <Button
                aria-label="下一页"
                size="small"
                appearance="subtle"
                icon={<ChevronRight20Regular />}
                disabled={current >= pages}
                onClick={() => filter({ page: current + 1 })}
              />
            </div>
          </div>
        </Card>
        {env && <Caption1 className="help">{db.networkOptions.enabled ? '打开时检测出口 IP（ipify）' + (db.networkOptions.dns ? '、DNS（dnsleak.dev）' : '') + (db.networkOptions.rtc ? '、WebRTC（Google STUN）' : '') + '。点击代理栏查看详情。' : '已关闭启动检测。可在「网络检测」中重新开启。'}</Caption1>}
        {!env && (
          <Caption1 className="help">
            <Button size="small" appearance="subtle" data-a="health" onClick={() => show('monitor')}>
              {db.health.checking ? '定时检查中…' : db.networkOptions.interval ? '每 '+db.networkOptions.interval+' 分钟检查' : '设置定时检查'}
            </Button>
            连通性测试通过选定节点访问 cp.cloudflare.com，失败后尝试 www.gstatic.com。点击结果查看详情。
          </Caption1>
        )}
      </main>
      <input
        type="file"
        accept=".json"
        ref={file}
        hidden
        onChange={async (e) => {
          const f = e.target.files[0]
          if (!f) return
          try {
            if (f.size > 2500000) throw Error('配置文件过大。')
            show('import', readConfig(JSON.parse(await f.text()), db))
          } catch (e) {
            notify(e instanceof SyntaxError ? '无效的 JSON 文件。' : e.message, 'error')
          }
        }}
      />
      {panel?.kind === 'setup' ? (
        <Setup {...context} refresh={refresh} finish={async (installed = false) => {
          await rpc('finishSetup')
          await refresh()
          setPanel(null)
          if (installed) notify('所选组件已安装，可以新建环境了。', 'success')
        }} />
      ) : panel &&
        (['edit', 'copy', 'new', 'many'].includes(panel.kind) ? (
          <Editor {...context} key={panel.nonce || panel.kind} />
        ) : (
          <Panels key={panel.kind} {...context} />
        ))}
      <Toaster toasterId={toasterId} position="bottom-end" limit={2} pauseOnHover />
    </div>
  )
}
createRoot(document.getElementById('root')).render(
  <RendererProvider renderer={renderer}>
    <FluentProvider theme={theme} lang="zh-CN">
      <Workspace />
    </FluentProvider>
  </RendererProvider>,
)
