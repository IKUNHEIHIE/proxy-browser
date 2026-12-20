import { useEffect, useState, useRef } from 'react'
import {
  Button,
  Dialog,
  DialogSurface,
  DialogBody,
  DialogContent,
  DialogActions,
  DialogTitle,
  TabList,
  Tab,
  Field,
  Input,
  Textarea,
  Select,
  Checkbox,
  RadioGroup,
  Radio,
  Combobox,
  Option,
  Link,
  Text,
  Caption1,
  Body1Strong,
  Subtitle2,
  Badge,
  MessageBar,
  MessageBarBody,
  Spinner,
  ProgressBar,
  Card,
  Accordion,
  AccordionHeader,
  AccordionItem,
  AccordionPanel,
  Tooltip,
  Menu,
  MenuTrigger,
  MenuPopover,
  MenuList,
  MenuItem,
  SplitButton,
  Table,
  TableHeader,
  TableHeaderCell,
  TableBody,
  TableRow,
  TableCell,
} from '@fluentui/react-components'
import {
  Dismiss20Regular,
  ArrowReset20Regular,
  CheckmarkCircle20Regular,
  Globe20Regular,
  WindowMultiple20Regular,
  ShieldTask20Regular,
  Options20Regular,
  Play20Regular,
  Search20Regular,
  ShieldCheckmark20Regular,
} from '@fluentui/react-icons'
import {
  initialForm,
  prepare,
  pages,
  daily,
  restrictions,
  controls,
  launchLabels,
  switchList,
  canvasModes,
  canvasMode,
  rtcModes,
  rtcMode,
  previewRows,
  review,
  colorProfiles,
  graphicsDefaults,
  engineChoices,
  engineAdvice,
  locationModes,
  positionFields,
  positionError,
} from './model.mjs'

import {
  preset,
  presetNames,
  preferences,
  numberedNames,
  batchRows,
  batchPlan,
  conflicts,
  routeHistory,
} from './editorLogic.mjs'

const tabs = [
  [0, '基础设置', WindowMultiple20Regular],
  [1, '网络与位置', Globe20Regular],
  [3, '设备与隐私', ShieldTask20Regular],
  [4, '启动与高级', Options20Regular],
]
const destinations = {
  浏览器: [0, 'engine'],
  版本: [0, 'engine'],
  分组: [0, 'group'],
  代理: [0, 'proxy'],
  出口: [0, 'proxy'],
  启动页: [4, 'urls'],
  时区: [1, 'timezone'],
  语言: [1, 'lang'],
  位置: [1, 'geo'],
  'TURN / UDP': [1, 'turnIp'],
  画布例外: [3, 'canvasAllow', 'canvas'],
  WebRTC: [1, 'rtcMode'],
  本地端口保护: [1, 'portGuard'],
  启动检测: [1, 'skipNetwork'],
  逻辑处理器: [3, 'cpu', 'device'],
  屏幕: [3, 'screen', 'device'],
  内存: [3, 'ram', 'device'],
  窗口: [3, 'size', 'device'],
  WebGL: [3, 'webglMode', 'gpu'],
  WebGPU: [3, 'webGPU', 'gpu'],
  硬件加速: [3, 'acceleration', 'gpu'],
  色彩: [3, 'colorProfile', 'gpu'],
  字体: [3, 'varyFonts', 'canvas'],
  音频: [3, 'nativeAudio', 'canvas'],
  Canvas: [3, 'canvasMode', 'canvas'],
  摄像头: [3, 'blockCamera', 'permissions'],
  麦克风: [3, 'blockMic', 'permissions'],
  本地网络: [3, 'blockLan', 'permissions'],
  设备名称: [3, 'localName', 'local'],
  'MAC 地址': [3, 'localMac', 'local'],
  指纹编号: [3, 'cpu', 'device'],
  'Do Not Track': [3, 'dnt', 'permissions'],
  启动参数: [4, 'launchOptions'],
}
const sizes = ['1024,768', '1280,720', '1366,768', '1440,900', '1600,900', '1920,1080']
const languages = ['zh-CN', 'zh-TW', 'en-US', 'en-GB', 'ja-JP', 'ko-KR', 'fr-FR', 'de-DE', 'es-ES']
const options = (list) =>
  list.map((item) => {
    const [k, v] = Array.isArray(item) ? item : [item, item]
    return (
      <option key={k} value={k}>
        {v}
      </option>
    )
  })

export function Editor({ db, show, act, run, rpc, panel, group, error, setError, busy, setDB }) {
  const { kind: mode, item: source } = panel
  const [f, setForm] = useState(() => initialForm(db, source, mode, group))
  const [tab, setTab] = useState(0),
    [checkResult, setCheck] = useState(''),
    [checking, setChecking] = useState(false)
  const [progress, setProgress] = useState(''),
    [status, setStatus] = useState('')
  const many = mode === 'many',
    edit = mode === 'edit'
  const title = { edit: '编辑环境', copy: '复制环境配置', many: '批量新建环境', new: '新建环境' }[mode]

  const [sections, setSections] = useState(['device', 'gpu'])
  const [extras, setExtras] = useState([])
  const [query, setQuery] = useState(null)
  const [route, setRoute] = useState(null)
  const [revealed, reveal] = useState(false)
  const [tplName, setTplName] = useState('')
  const [tplInfo, setTplInfo] = useState('')
  const [prefix, setPrefix] = useState('环境'),
    [amount, setAmount] = useState('5')
  const [assignments, setAssignments] = useState({}),
    [previewing, setPreviewing] = useState(false)
  const [removing, setRemoving] = useState(false)
  const scroll = useRef(null)
  function jump(label) {
    const [target, field, section] = destinations[label] || [0, 'name']
    setTab(target)
    if (section) setSections((s) => Array.from(new Set([...s, section])))
    requestAnimationFrame(() => {
      const element =
        scroll.current?.querySelector(
          field === 'geo' ? '[aria-label="位置模式"] [aria-selected=true]' : '[name="' + field + '"]',
        ) || scroll.current?.querySelector('[data-part="' + section + '"] button')
      element?.scrollIntoView({ block: 'center' })
      element?.focus({ preventScroll: true })
    })
  }
  function showProblem(p) {
    if (p.tab === 0) jump('名称')
    else if (p.tab === 2) jump('启动页')
    else if (p.tab === 3) {
      setSections(['device', 'gpu', 'canvas', 'local', 'permissions'])
      jump(
        /名称|MAC/.test(p.text)
          ? '设备名称'
          : /画布|Canvas/.test(p.text)
            ? 'Canvas'
            : /处理器|内存/.test(p.text)
              ? '逻辑处理器'
              : 'WebGL',
      )
    } else if (p.tab === 1)
      jump(
        /端口/.test(p.text)
          ? '本地端口保护'
          : /TURN|UDP|WebRTC/.test(p.text)
            ? 'WebRTC'
            : /坐标|精度|经度|纬度/.test(p.text)
              ? '位置'
              : '代理',
      )
    else jump('启动参数')
  }
  const update = (patch) =>
    setForm((s) => {
      const next = { ...s, ...patch }
      if (
        patch.engine &&
        patch.engine !== s.engine &&
        (many || mode === 'new') &&
        !s.template &&
        !s.graphicsChosen
      ) {
        Object.assign(next, graphicsDefaults(next.engine, db))
        if (next.noGL || next.strictGL || next.noGPU) next.warp = false
      }
      if ('warp' in patch || 'colorProfile' in patch) next.graphicsChosen = true
      if ('proxy' in patch && patch.proxy && patch.proxy !== 'system') next.requireProxy = true
      if (patch.engine && patch.engine !== s.engine) {
        next.ipZone = [db.fpKey, db.legacyKey].includes(patch.engine) && next.ipZone
        if (
          !edit &&
          !s.template &&
          ![db.fpKey, db.legacyKey].includes(s.engine) &&
          [db.fpKey, db.legacyKey].includes(patch.engine)
        )
          next.ipZone = true
        if (s.template) next.template = ''
      }
      if (next.proxy && next.proxy !== 'system') next.restrictRtc = true
      else next.probeUdp = false
      if (next.rtcPolicy === 'off') next.probeUdp = false
      if (next.rtcPolicy !== 'udp') next.turnIp = ''
      if (!next.canvasFrames) next.canvasAllow = ''
      if (next.blockCanvas || next.canvasFrames) next.varyCanvas = false
      if (next.engine !== db.fpKey || next.warp) next.gpuModel = ''
      if (next.engine !== db.fpKey) {
        if (next.cpu === 'native') next.cpu = ''
        if (next.ram === 'native') next.ram = ''
      }
      if (![db.fpKey, db.legacyKey].includes(next.engine)) next.localName = next.localMac = ''
      if (!('template' in patch) && s.template && Object.keys(patch).some((k) => k in preset(s.engine, db)))
        next.template = ''
      if (next.strictGL || next.warp || next.noGPU) next.preferGPU = false
      if (!next.portGuard) next.portAllow = ''
      return next
    })
  const bind = (name) => ({ name, value: f[name], onChange: (e) => update({ [name]: e.target.value }) })
  const check = (name, label, disabled = false, force = false, inverted = false) => (
    <Checkbox
      key={name}
      name={name}
      label={label}
      disabled={disabled}
      checked={force || (inverted ? !f[name] : !!f[name])}
      onChange={(_, d) => update({ [name]: inverted ? !d.checked : d.checked })}
    />
  )
  const active = db.profiles.filter((p) => !p.trash)
  const modern = f.engine === db.fpKey,
    legacy = f.engine === db.legacyKey
  const installed = db.choices.some((c) => c.key === db.fpKey)
  const engines = engineChoices(db, mode, source.engine)
  const engine = engines.find((c) => c.key === f.engine)
  const urls = pages(f.urls),
    system = f.proxy === 'system',
    inline = f.proxy === 'inline',
    bound = !!f.proxy && !system
  const rtc = rtcMode(f, bound),
    canvas = canvasMode(f, modern)

  const recommended = preset(f.engine, db)
  const routeKey = f.proxy === 'inline' ? f.link : f.proxy
  const result = route?.key === routeKey ? route.value : null
  const repeated = conflicts(db, result, f.id)
  const routes = [
    ['system', '跟随系统 · 可能直连'],
    ['', '直接连接 · 跳过系统代理'],
    ...db.nodes.map((n) => [n.id, n.name + ' · ' + n.kind]),
    ['inline', '＋ 添加并绑定新代理'],
  ]
  const byId = new Map(db.nodes.map((n) => [n.id, n]))
  const proxyLabel = routes.find(([id]) => id === f.proxy)?.[1] || '节点不可用'
  function chooseProxy(proxy) {
    if (proxy === undefined) return
    setQuery(null)
    if (proxy === f.proxy) return
    if (inline || proxy === 'inline') setAssignments({})
    update({ proxy, verifyRoute: !!proxy && proxy !== 'system' })
    setRoute(null)
    setCheck('')
    reveal(false)
  }
  function testRoute() {
    run(async () => {
      setRoute(null)
      reveal(false)
      setCheck('')
      setChecking(true)
      try {
        const value = await rpc('routePreview', {
          id: f.proxy || 'direct',
          ...(inline ? { link: f.link } : {}),
        })
        setRoute({ key: routeKey, value })
      } finally {
        setChecking(false)
      }
    })
  }
  const skip = f.skipNetwork || !db.networkOptions.enabled
  const autoLocale = f.ipLang || ((modern || legacy) && f.ipZone)
  const usesIP = autoLocale || f.geo === 'ip'
  const sharesPosition = f.geo === 'ip' || f.geo === 'custom'
  function localeSelect(name, flag, fallback, choices) {
    return (
      <Select
        name={name}
        value={f[flag] ? 'ip' : f[name]}
        onChange={(e) => {
          const value = e.target.value
          update(value === 'ip' ? { [flag]: true } : { [flag]: false, [name]: value })
        }}
      >
        {options([['ip', '跟随出口 IP'], ['', fallback], ...choices])}
      </Select>
    )
  }
  const defaults = Object.entries(recommended).every(([k, v]) => f[k] === v)
  const graphicsBlocked = f.strictGL || f.noGL || f.noGPU
  const gpuModels = db.gpuModels || []
  const hardware = gpuModels.find((m) => m.name === f.gpuModel)
  const fixedRenderer = !!f.gpuModel || f.warp
  const selectedOptions = switchList(f.launchOptions)
  const webGPUField = (
    <Field label="WebGPU">
      <Select
        name="webGPU"
        value={f.noWebGPU ? 'off' : ''}
        onChange={(e) => update({ noWebGPU: e.target.value === 'off' })}
      >
        {options([
          ['', '真实 · 使用本机适配器'],
          ['off', '禁用 · 拒绝分配适配器'],
        ])}
      </Select>
    </Field>
  )
  const supports = modern || legacy
  const [batch, setBatch] = useState([])
  const [previous, setPrevious] = useState(null)
  const [index, setIndex] = useState(0)
  const [generating, setGenerating] = useState(false)
  const [previewError, setPreviewError] = useState('')
  const plan = many ? batchRows(f) : []
  const historyFor = routeHistory(db, plan, assignments, f.proxy)
  const names = plan.slice(0, 200).map((r) => r.name)
  const selected = Math.min(index, Math.max(0, names.length - 1))
  const draft = batch[selected] || (edit ? source : null)
  const rows = supports ? previewRows(f, db, draft) : []
  const before = previous || (edit ? { form: source, drafts: [source] } : null)
  const prior =
    before && supports && before.drafts[selected]
      ? Object.fromEntries(previewRows(before.form, db, before.drafts[selected]))
      : {}
  const problems = review(f, db)
  if (!many && f.name.trim() && active.some(p=>p.id!==f.id && p.name===f.name.trim()))
    problems.push({tab:0,block:false,text:'已有同名环境，请核对名称。'})
  if (many && plan.length > 200)
    problems.push({tab:0,block:true,text:'一次最多创建 200 个环境。'})
  const conflict = problems.find((x) => x.block)
  async function generate() {
    if (generating) return
    setGenerating(true)
    setPreviewError('')
    try {
      const { items } = await rpc('preview', { count: many ? 200 : 1 })
      setPrevious(batch.length || draft ? { form: f, drafts: batch.length ? batch : [source], batch } : null)
      setBatch(items)
      if (edit) update({ rotate: true })
      setError('')
    } catch (e) {
      setPreviewError(e.message)
    } finally {
      setGenerating(false)
    }
  }
  useEffect(() => {
    if (supports && !edit && !batch.length) generate()
  }, [supports])
  function resetDraft() {
    if (!previous) return
    setBatch(previous.batch)
    if (edit) update({ rotate: !!previous.batch.length })
    setPrevious(null)
  }
  const network =
    f.requireProxy && !bound
      ? '已启用「仅限绑定代理」。请选择或添加节点。'
      : system
        ? '网络跟随系统，可能直连。'
        : bound
          ? '通过独立的 Xray 进程连接，强制限制非代理 UDP。'
          : '直连将跳过系统代理。'
  function describe(f) {
    const engine = db.choices.find((c) => c.key === f.engine)
    const modern = f.engine === db.fpKey,
      legacy = f.engine === db.legacyKey
    const inline = f.proxy === 'inline',
      system = f.proxy === 'system',
      bound = !system && !!f.proxy
    const sharesPosition = f.geo === 'custom' || f.geo === 'ip'
    const hardware = gpuModels.find((m) => m.name === f.gpuModel)
    const colorLabel = colorProfiles.find(([key]) => key === f.colorProfile)?.[1]
    const node = db.nodes.find((n) => n.id === f.proxy)
    const urls = pages(f.urls)
    return [
      ['浏览器', engine?.title || '不可用'],
      ['版本', engine?.version || '—'],
      ['分组', f.group || '未分组'],
      ['启动检测', f.skipNetwork || !db.networkOptions.enabled ? '不自动检测' : '跟随全局'],
      [
        '出口',
        result ? (revealed ? result.ip : (result.country || '已检测') + ' · ' + result.ms + ' ms') : '尚未检测',
      ],
      ['代理', inline ? f.nodeName || '新代理' : node?.name || (system ? '跟随系统' : '直连')],
      [
        '启动页',
        urls.error ? '请检查网址' : f.restoreTabs ? '优先恢复上次标签页' : urls.urls.length + ' 个网址',
      ],
      ['语言', f.ipLang ? '跟随出口 IP' : f.lang || '跟随浏览器'],
      ['时区', modern || legacy ? (f.ipZone ? '跟随出口 IP' : f.timezone || '跟随系统') : '跟随系统'],
      [
        '位置',
        locationModes.find(([mode]) => mode === f.geo)?.[1] +
          (sharesPosition ? (f.geoAllow ? ' · 始终允许' : ' · 每次询问') : ''),
      ],
      ['窗口', f.maximize ? '最大化' : f.size.replace(',', ' × ') || (modern ? '适应可用区域' : '浏览器默认')],
      ...(modern ? [['字体', f.varyFonts ? '限制字体' : '系统字体']] : []),
      ...(modern || legacy ? [['音频', f.nativeAudio ? '浏览器默认' : '隔离渲染']] : []),
      ['摄像头', f.blockCamera ? '禁止' : '浏览器权限'],
      ['麦克风', f.blockMic ? '禁止' : '浏览器权限'],
      ['本地网络', f.blockLan ? '限制局域网和回环' : '浏览器权限'],
      ['本地端口保护', f.portGuard ? (f.portAllow ? '例外 ' + f.portAllow : '无例外') : '未开启'],
      ['Do Not Track', f.dnt === 'on' ? '开启' : f.dnt === 'off' ? '关闭' : '浏览器默认'],
      ['WebGPU', f.noWebGPU ? '禁用适配器' : '浏览器默认'],
      ['硬件加速', f.noGPU || f.strictGL ? '关闭' : f.warp ? 'WARP' : f.preferGPU ? '优先开启' : '默认'],
      ...(f.launchOptions ? [['启动参数', switchList(f.launchOptions).length + ' 项']] : []),
      ['WebRTC', rtcModes[rtcMode(f, bound)]],
      ...(f.rtcPolicy === 'udp' ? [['TURN / UDP', f.turnIp ? f.turnIp + ':3478' : '待填写']] : []),
      ...(f.probeUdp ? [['节点 UDP 探测', '随网络检测']] : []),
      [
        'WebGL',
        f.gpuModel ||
          (f.warp
            ? 'Windows WARP'
            : f.strictGL
              ? '严格限制'
              : f.noGL
                ? '限制页面'
                : f.noGPU
                  ? '禁用 GPU'
                  : '浏览器自动'),
      ],
      ...(hardware ? [['WebGPU 架构要求', hardware.architecture]] : []),
      ...(!legacy ? [['色彩', colorLabel]] : []),
      ['Canvas', canvasModes[canvasMode(f, modern)]],
      ...(f.canvasAllow
        ? [
            [
              '画布例外',
              new Set(
                f.canvasAllow
                  .toLowerCase()
                  .split('\n')
                  .map((x) => x.trim())
                  .filter(Boolean),
              ).size + ' 个域名',
            ],
          ]
        : []),
      [
        '关闭的接口',
        [f.blockDevices ? '外设' : '', f.blockXR ? 'XR / 投屏' : ''].filter(Boolean).join('、') || '无',
      ],
    ]
  }
  const facts = describe(f)
  const oldFacts = edit ? Object.fromEntries(describe(initialForm(db, source, mode, group))) : {}

  const locked = busy || query !== null || !engine || (supports && (generating || !draft))
  function save(e, follow) {
    e?.preventDefault()
    if (locked) return
    if (conflict) {
      showProblem(conflict)
      setError(conflict.text)
      return
    }
    if (edit && !f.name.trim()) {
      jump('名称')
      setError('请填写环境名称。')
      return
    }
    try {
      if (many && !previewing) {
        if (!names.length || plan.length > 200) {
          setTab(0)
          throw Error('每行填写一个环境名称，最多 200 个。')
        }
        setError('')
        setPreviewing(true)
        return
      }
      const [op, data] = many ? ['add', batchPlan(f, db, assignments)] : prepare(f, mode, db)
      if (supports && batch.length)
        data.tickets = batch.slice(0, many ? data.items.length : 1).map((x) => x.key)
      act(op, data, edit ? null : { view: 'env' }, follow)
    } catch (e) {
      setError(e.message)
    }
  }
  function install(id) {
    run(async () => {
      setProgress('准备下载…')
      const timer = setInterval(async () => {
        try {
          const r = await rpc('progress')
          if (r.progress) setProgress((old) => (old ? r.progress : ''))
        } catch {}
      }, 700)
      try {
        const { choices } = await rpc('install', { id })
        setDB((old) => ({ ...old, choices }))
        setStatus('已安装并选中该版本')
        update({ engine: id === db.fpKey ? id : 'CFT ' + id })
        if (id === db.fpKey) setTab(3)
      } finally {
        clearInterval(timer)
        setProgress('')
      }
    })
  }
  function checkNode() {
    run(async () => {
      setChecking(true)
      setCheck('')
      try {
        setCheck((await rpc('check', inline ? { link: f.link } : { id: f.proxy })).msg)
      } finally {
        setChecking(false)
      }
    })
  }

  const stored = (db.templates || []).find((x) => x.id === f.template)
  function template(id) {
    setRemoving(false)
    setTplInfo('')
    setError('')
    if (!id) {
      update({ template: '' })
      return
    }
    const personal = (db.templates || []).find((x) => x.id === id)
    if (personal || presetNames[id]) {
      const base = preset(f.engine, db, id)
      update({
        ...base,
        ...(personal ? preferences(personal, db) : {}),
        template: id,
        graphicsChosen: !!personal,
      })
      return
    }
    const p = active.find((x) => x.id === id)
    const patch = { template: id }
    if (p) {
      for (const name of ['group', 'tags', ...Object.keys(daily)]) patch[name] = p[name]
      for (const key of ['blockCamera', 'blockMic', 'blockLan']) patch[key] = !!p[key]
      for (const key of Object.keys(controls)) patch[key] = p[key] ?? controls[key]
      patch.rtcPolicy = p.rtcPolicy === 'udp' ? 'off' : p.rtcPolicy || ''
      patch.turnIp = ''
      patch.probeUdp = false
      patch.canvasFrames = !!p.canvasFrames
      patch.canvasAllow = ''
      patch.varyCanvas = modern && p.engine === db.fpKey && !!p.varyCanvas
      patch.ipLang = !!p.ipLang
      patch.skipNetwork = !!p.skipNetwork
      Object.assign(patch, {
        geo: p.geo === 'custom' ? 'block' : p.geo,
        geoAllow: false,
      })
      if ((modern || legacy) && [db.fpKey, db.legacyKey].includes(p.engine)) {
        patch.ipZone = !!p.ipZone
        patch.timezone = p.timezone
      }
      if (!legacy)
        Object.assign(patch, {
          warp: p.warp,
          colorProfile: p.colorProfile,
          gpuModel: modern ? p.gpuModel : '',
        })
      if (modern && p.engine === db.fpKey) patch.varyFonts = !!p.varyFonts
    }
    update(patch)
  }
  function changeTemplate(remove) {
    run(async () => {
      const res = await rpc(
        remove ? 'deleteTemplate' : 'saveTemplate',
        remove ? { id: stored.id } : { name: tplName, profile: preferences(f, db) },
      )
      setDB((d) => ({ ...d, templates: res.templates }))
      setTplInfo(remove ? '模板已删除，当前表单保持不变。' : '已保存为本地模板。')
      setTplName('')
      setRemoving(false)
      update({ template: remove ? '' : res.templates.at(-1).id })
    })
  }
  const fieldDefaults = {
    语言: ['ipLang', 'lang'],
    时区: ['ipZone', 'timezone'],
    位置: ['geo', 'geoAllow'],
    WebRTC: ['rtcPolicy', 'turnIp', 'probeUdp', 'restrictRtc'],
    本地端口保护: ['portGuard', 'portAllow'],
    Canvas: ['blockCanvas', 'canvasFrames', 'varyCanvas', 'canvasAllow'],
    WebGPU: ['noWebGPU'],
    WebGL: ['gpuModel', 'warp', 'strictGL', 'noGL', 'noGPU'],
    硬件加速: ['noGPU', 'preferGPU', 'strictGL', 'warp', 'gpuModel'],
    逻辑处理器: ['cpu'],
    屏幕: ['screen'],
    内存: ['ram'],
    窗口: ['size', 'zoom', 'maximize'],
    色彩: ['colorProfile'],
    字体: ['varyFonts'],
    音频: ['nativeAudio'],
    摄像头: ['blockCamera'],
    麦克风: ['blockMic'],
    本地网络: ['blockLan'],
    'Do Not Track': ['dnt'],
    启动参数: ['launchOptions'],
    启动检测: ['skipNetwork'],
  }
  const values = Object.fromEntries([...facts, ...rows])
  const old = { ...oldFacts, ...prior }
  function detail(key) {
    const v = values[key]
    if (v === undefined) return null
    const changed = old[key] && old[key] !== v
    const keys = fieldDefaults[key]
    const reset = keys?.some((k) => f[k] !== recommended[k])
    return (
      <div key={key} className={changed || reset ? 'changed' : ''}>
        <dt>
          {destinations[key] ? (
            <Link data-jump={key} onClick={() => jump(key)}>
              {key}
            </Link>
          ) : (
            key
          )}
        </dt>
        <dd>
          {changed && <del>{old[key]}</del>}
          <span data-preview={key}>{v}</span>
          {reset && (
            <Tooltip content={'恢复' + key + '推荐值'} relationship="label">
              <Button
                size="small"
                appearance="subtle"
                data-reset={key}
                icon={<ArrowReset20Regular />}
                onClick={() => update(Object.fromEntries(keys.map((k) => [k, recommended[k]])))}
              />
            </Tooltip>
          )}
        </dd>
      </div>
    )
  }
  const groups = [
    ['网络与位置', ['代理', '出口', '时区', '语言', '位置', 'WebRTC', 'TURN / UDP']],
    ['设备与显示', ['逻辑处理器', '内存', '屏幕', 'WebGL', 'WebGPU', '硬件加速']],
    ['隐私与启动', ['Canvas', '画布例外', '本地端口保护', '启动检测', '启动页']],
  ]
  const more = Object.keys(values).filter(
    (k) => !['浏览器', '版本', ...groups.flatMap((g) => g[1]), '设备名称', 'MAC 地址', '指纹编号'].includes(k),
  )
  const routeControls = (
    <>
      <Field label="代理节点" className="wide">
        <Combobox
          name="proxy"
          disabled={busy}
          freeform
          autoComplete="off"
          value={query ?? proxyLabel}
          selectedOptions={[f.proxy || 'direct']}
          placeholder="搜索名称、协议、地址或地区关键字"
          onFocus={(e) => e.target.select()}
          onChange={(e) => setQuery(e.target.value)}
          onBlur={() => setQuery(null)}
          onOptionSelect={(_, d) => chooseProxy(d.optionValue === 'direct' ? '' : d.optionValue)}
        >
          {routes
            .filter(([key, label]) =>
              (label + ' ' + (byId.get(key)?.address || ''))
                .toLowerCase()
                .includes((query || '').trim().toLowerCase()),
            )
            .map(([id, label]) => {
              const n = byId.get(id),
                status = n?.checks?.[0]
              return (
                <Option key={id} data-route={id || 'direct'} value={id || 'direct'} text={label}>
                  {label}{' '}
                  {status && (
                    <Badge appearance="tint" color={status.ok ? 'success' : 'warning'}>
                      {status.ok ? status.ms + ' ms' : '上次异常'}
                    </Badge>
                  )}
                </Option>
              )
            })}
        </Combobox>
      </Field>
      {inline && (
        <>
          <Field className="wide" label="代理名称">
            <Input {...bind('nodeName')} maxLength={80} placeholder="留空使用节点备注或地址" />
          </Field>
          <Field
            className="wide"
            label="节点链接"
            required
            hint="保存环境时同时添加到代理管理。批量创建共用此节点。"
          >
            <Textarea
              name="link"
              value={f.link}
              maxLength={8192}
              rows={4}
              spellCheck={false}
              disabled={busy}
              onChange={(_, d) => {
                update({ link: d.value })
                setCheck('')
                setRoute(null)
                reveal(false)
              }}
              placeholder="粘贴单条节点分享链接"
            />
          </Field>
        </>
      )}

      <div className="wide between routeActions">
        <div className="line">
          <Button
            size="small"
            onClick={() => chooseProxy('inline')}
            disabled={inline || busy}
            data-a="addRoute"
          >
            ＋ 添加代理
          </Button>
          {bound && (
            <Button size="small" disabled={busy} onClick={checkNode}>
              本地校验
            </Button>
          )}
          <Button
            size="small"
            appearance="primary"
            icon={checking ? <Spinner size="tiny" /> : <Search20Regular />}
            data-a="routePreview"
            disabled={busy || (inline && !f.link.trim())}
            onClick={testRoute}
          >
            检测出口 IP
          </Button>
        </div>
        {check('requireProxy', '仅限绑定代理')}
      </div>
      <Caption1 className="wide">
        {checkResult || network} {f.requireProxy && bound ? '需保留节点绑定。' : ''}
        手动检测会访问 ipwho.is 和 api6.ipify.org。
      </Caption1>
      {bound && (
        <div className="wide">
          {check('verifyRoute', '启动前验证节点连通性', skip)}
          <Caption1>
            {skip
              ? '已暂停自动网络检测，预检不执行。'
              : '通过该节点请求 Cloudflare，失败后尝试 Google。均未通过时取消启动。'}
          </Caption1>
        </div>
      )}
      {result && (
        <Card appearance="outline" className="wide device">
          <div className="between">
            <Body1Strong>
              线路出口 · {result.country || '地区未知'} · {result.zone || '时区未知'}
            </Body1Strong>
            <Button size="small" onClick={() => reveal(!revealed)}>
              {revealed ? '隐藏 IP' : '显示 IP'}
            </Button>
          </div>
          <Text>
            {revealed ? result.ip : 'IP 已隐藏'} · IPv6{' '}
            {result.ipv6 ? (revealed ? result.ipv6 : '可达') : '未确认'}
          </Text>
          <Caption1>
            检测于 {result.time} · 地区请求 {result.ms} ms。环境实际出口以启动后的浏览器检测为准。
          </Caption1>
          {repeated.length > 0 && (
            <MessageBar intent="warning">
              <MessageBarBody>与历史出口相同 · {repeated.join('、')}</MessageBarBody>
            </MessageBar>
          )}
        </Card>
      )}
    </>
  )
  const fold = (part, label, children) => (
    <AccordionItem key={part} data-part={part} value={part}>
      <AccordionHeader>{label}</AccordionHeader>
      <AccordionPanel>
        <div className="fields">{children}</div>
      </AccordionPanel>
    </AccordionItem>
  )
  return (
    <Dialog
      open
      onOpenChange={(_, d) => {
        if (!d.open) show(null)
      }}
    >
      <DialogSurface className="editor" data-dialog={mode}>
        <form onSubmit={save} noValidate autoComplete="off">
          <DialogBody>
            <DialogTitle
              action={
                <Button
                  appearance="subtle"
                  icon={<Dismiss20Regular />}
                  aria-label="关闭"
                  disabled={busy}
                  onClick={() => show(null)}
                />
              }
            >
              {title}
            </DialogTitle>
            <DialogContent className="editorContent">
              {!previewing && (
                <TabList aria-label="环境设置" selectedValue={tab} onTabSelect={(_, d) => setTab(d.value)}>
                  {tabs.map(([i, label, Icon]) => (
                    <Tab data-step={i} key={label} value={i} icon={<Icon />}>
                      {label}
                    </Tab>
                  ))}
                </TabList>
              )}
              {previewing ? (
                <section className="plan">
                  <div className="between">
                    <Subtitle2>确认创建 {plan.length} 个环境</Subtitle2>
                    <Badge appearance="tint">
                      {engine?.title} · {f.group || '未分组'} · {values['位置']}
                    </Badge>
                  </div>
                  <Caption1>
                    {inline ? '新增代理由本批环境共用。' : '可逐行改选已保存节点。'}{' '}
                    逐行选择节点会锁定代理，自动网络检测开启时还会在启动前验证连通性。出口对比仅参考本机历史记录。
                  </Caption1>
                  <Table size="small" aria-label="批量预览">
                    <TableHeader>
                      <TableRow>
                        {['环境名称', '设备预览', '代理节点', '检查结果'].map((x) => (
                          <TableHeaderCell key={x}>{x}</TableHeaderCell>
                        ))}
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {plan.map(({ key, name, repeated }, i) => {
                        const proxy = assignments[key] ?? f.proxy
                        const duplicate = active.some((x) => x.name === name) || repeated
                        const shared = historyFor(proxy)
                        const device = supports ? previewRows(f, db, batch[i]) : []
                        const missing = f.requireProxy && (!proxy || proxy === 'system')
                        return (
                          <TableRow key={key}>
                            <TableCell>
                              {i + 1} · {name}
                            </TableCell>
                            <TableCell>
                              {device.length
                                ? device
                                    .slice(0, modern ? 3 : 1)
                                    .map(([k,v]) => k==='逻辑处理器' && /^\d+$/.test(v) ? v+' 线程' : v)
                                    .join(' / ')
                                : '浏览器默认'}
                            </TableCell>
                            <TableCell>
                              <Select
                                aria-label={'第 ' + (i + 1) + ' 行代理'}
                                value={proxy}
                                disabled={inline}
                                onChange={(e) => setAssignments({ ...assignments, [key]: e.target.value })}
                              >
                                {options(routes.filter(([id]) => (inline ? id === 'inline' : id !== 'inline')))}
                              </Select>
                            </TableCell>
                            <TableCell>
                              <Badge
                                appearance="tint"
                                color={duplicate || missing ? 'danger' : shared ? 'warning' : 'informative'}
                              >
                                {duplicate
                                  ? '名称重复'
                                  : missing
                                    ? '需要绑定节点'
                                    : shared
                                      ? shared
                                      : proxy === 'system'
                                        ? '跟随系统'
                                        : !proxy
                                          ? '直接连接'
                                          : '已分配'}
                              </Badge>
                            </TableCell>
                          </TableRow>
                        )
                      })}
                    </TableBody>
                  </Table>
                </section>
              ) : (
                <div className="editorBody">
                  <section
                    ref={scroll}
                    role="tabpanel"
                    key={tab}
                    aria-label={tabs.find((t) => t[0] === tab)[1]}
                    className="fields"
                  >
                    {tab === 0 && (
                      <>
                        {many && (
                          <div className="wide line numberTools">
                            <Input
                              aria-label="名称前缀"
                              value={prefix}
                              maxLength={90}
                              placeholder="名称前缀"
                              onChange={(e) => setPrefix(e.target.value)}
                            />
                            <Input
                              aria-label="创建数量"
                              type="number"
                              min={1}
                              max={200}
                              value={amount}
                              onChange={(e) => setAmount(e.target.value)}
                            />
                            <Button
                              data-a="numbered"
                              onClick={() => {
                                try {
                                  update({ names: numberedNames(prefix, amount) })
                                  setError('')
                                } catch (e) {
                                  setError(e.message)
                                }
                              }}
                            >
                              生成编号
                            </Button>
                          </div>
                        )}
                        {many ? (
                          <Field
                            className="wide"
                            label="环境名称 · 每行一个"
                            required
                            hint="每次最多 200 个环境，分别保存浏览数据。"
                          >
                            <Textarea {...bind('names')} rows={4} />
                          </Field>
                        ) : (
                          <Field label="环境名称" required={edit}>
                            <Input {...bind('name')} maxLength={100} placeholder="留空则自动编号" />
                          </Field>
                        )}
                        <Field label="分组">
                          <Combobox
                            name="group"
                            freeform
                            value={f.group}
                            selectedOptions={f.group ? [f.group] : []}
                            placeholder="选择或输入新分组"
                            onChange={(e) => update({ group: e.target.value.slice(0, 32) })}
                            onOptionSelect={(_, d) => update({ group: d.optionValue || '' })}
                          >
                            {db.groups.map((g) => (
                              <Option key={g} value={g}>
                                {g}
                              </Option>
                            ))}
                          </Combobox>
                        </Field>
                        <Field
                          label="浏览器及版本"
                          hint={
                            !engine
                              ? '当前版本缺失，请先恢复。'
                              : edit
                                ? '更换内核请复制为新环境。'
                                : engine.pinned
                                  ? modern
                                    ? '第三方固定版，不会自动更新。'
                                    : '固定版不自动更新，仅用于可信站点测试。'
                                  : '跟随系统浏览器更新。'
                          }
                        >
                          <Select {...bind('engine')} disabled={edit || busy}>
                            {!engine && <option value={f.engine}>{f.engine}（不可用）</option>}
                            {options(
                              engines.map((c) => [
                                c.key,
                                c.title + ' ' + c.version + ' · ' + (c.pinned ? '固定版' : '系统'),
                              ]),
                            )}
                          </Select>
                        </Field>
                        <Field label="配置模板" hint="套用偏好会替换对应设置，保留名称和代理。">
                          <Select
                            name="template"
                            value={f.template || (defaults ? 'daily' : '')}
                            onChange={(e) => template(e.target.value)}
                          >
                            <option value="" disabled>
                              当前设置
                            </option>
                            <optgroup label="官方模板">
                              {options(Object.entries({ ...presetNames, daily: '日常浏览 · 推荐' }))}
                            </optgroup>
                            {!!db.templates?.length && (
                              <optgroup label="本地模板">
                                {db.templates.map((t) => (
                                  <option key={t.id} value={t.id} disabled={t.engine !== f.engine}>
                                    {t.name}
                                    {t.engine !== f.engine ? ' · 需要 ' + t.engine : ''}
                                  </option>
                                ))}
                              </optgroup>
                            )}
                            {!!active.length && (
                              <optgroup label="复用已有环境偏好">
                                {options(active.map((p) => [p.id, '#' + p.number + ' ' + p.name]))}
                              </optgroup>
                            )}
                          </Select>
                        </Field>
                        {f.template === 'private' && (
                          <Caption1 className="wide">
                            增强隐私会禁用定位、WebRTC、WebGPU 和画布读取，并暂停自动网络检测和基于 IP
                            的地区查询。
                          </Caption1>
                        )}
                        {f.template === 'dev' && (
                          <Caption1 className="wide">
                            开发调试允许访问本地服务，保留原生画布，关闭自动网络检测和地区查询。
                          </Caption1>
                        )}
                        <Card appearance="outline" className="wide device routeCard">
                          <div className="fields">{routeControls}</div>
                        </Card>
                        <Accordion
                          className="wide folds"
                          multiple
                          collapsible
                          openItems={extras}
                          onToggle={(_, d) => setExtras(d.openItems)}
                        >
                          {fold(
                            'meta',
                            '平台、标签与备注',
                            <>
                              {' '}
                              <Field label="平台名称">
                                <Input {...bind('platform')} maxLength={100} placeholder="例如 项目后台" />
                              </Field>
                              <Field label="账号别名">
                                <Input {...bind('alias')} maxLength={100} placeholder="仅用于搜索" />
                              </Field>
                              <Field label="标签">
                                <Input {...bind('tags')} maxLength={128} placeholder="多个标签用逗号分隔" />
                              </Field>
                              <Field className="wide" label="备注">
                                <Textarea
                                  {...bind('note')}
                                  maxLength={2000}
                                  rows={3}
                                  placeholder="仅保存在本机"
                                />
                              </Field>
                            </>,
                          )}
                          {fold(
                            'start',
                            '启动网址',
                            <>
                              {' '}
                              <Field
                                className="wide"
                                label="启动标签页"
                                validationState={urls.error ? 'error' : 'none'}
                                validationMessage={urls.error}
                                hint="每行一个网址，省略协议时使用 HTTPS。最多 12 个，自动去重。"
                              >
                                <Textarea {...bind('urls')} rows={3} placeholder="https://example.org" />
                              </Field>
                            </>,
                          )}
                          {fold(
                            'templates',
                            '保存与管理模板',
                            <>
                              <Caption1 className="wide">
                                仅保存当前内核的偏好，不保存账号、站点、代理、坐标、设备标识和例外列表。自定义定位和指定
                                TURN 会改为禁止，位置授权改为每次询问。
                              </Caption1>
                              <Input
                                name="templateName"
                                maxLength={40}
                                aria-label="模板名称"
                                placeholder="输入新模板名称"
                                value={tplName}
                                onChange={(e) => setTplName(e.target.value)}
                              />
                              <div className="line">
                                <Button
                                  data-a="saveTemplate"
                                  disabled={busy || !tplName.trim()}
                                  onClick={() => changeTemplate(false)}
                                >
                                  保存为模板
                                </Button>
                                {stored && (
                                  <Button
                                    disabled={busy}
                                    onClick={() => (removing ? changeTemplate(true) : setRemoving(true))}
                                  >
                                    {removing ? '确认删除' : '删除此模板'}
                                  </Button>
                                )}
                              </div>
                              {tplInfo && <Caption1 className="wide">{tplInfo}</Caption1>}
                            </>,
                          )}
                          {!edit &&
                            !installed &&
                            fold(
                              'engine',
                              '安装其他内核',
                              <>
                                {' '}
                                {!edit && (
                                  <div className="wide downloads">
                                    {!installed && (
                                      <Button size="small" disabled={busy} onClick={() => install(db.fpKey)}>
                                        下载第三方 Chromix · 约 207 MB
                                      </Button>
                                    )}
                                    <Caption1>
                                      {progress ||
                                        status ||
                                        'Chrome for Testing 的查询与安装已移至「版本与数据」。'}
                                    </Caption1>
                                    {progress && <ProgressBar aria-label="内核下载中" />}
                                  </div>
                                )}
                              </>,
                            )}
                        </Accordion>
                      </>
                    )}
                    {tab === 1 && (
                      <>
                        <Card appearance="outline" className="wide device">
                          <div className="fields">{routeControls}</div>
                        </Card>
                        <Card appearance="outline" className="wide device">
                          <div className="between">
                            <Body1Strong>语言与时区</Body1Strong>
                            <Badge appearance="tint" color={autoLocale ? 'brand' : 'informative'}>
                              {autoLocale ? '启动时匹配' : '使用所选设置'}
                            </Badge>
                          </div>
                          <div className="fields">
                            <Field label="语言偏好">
                              {localeSelect('lang', 'ipLang', '跟随浏览器', [
                                ...new Set([...languages, ...db.languages]),
                              ])}
                            </Field>
                            <Field label="时区">
                              {modern || legacy ? (
                                localeSelect('timezone', 'ipZone', '跟随系统', db.zones.filter(Boolean))
                              ) : (
                                <Select disabled>
                                  <option>跟随系统 · 当前内核限定</option>
                                </Select>
                              )}
                            </Field>
                          </div>
                          <Caption1>
                            {autoLocale
                              ? '每次启动向 ipwho.is 查询出口地区。语言按地区推断，运行中保持不变。定位失败时沿用原设置。'
                              : '语言和时区使用所选设置。'}
                            {f.ipLang && f.lang ? ' 备用语言为 ' + f.lang + '。' : ''}
                            {(modern || legacy) && f.ipZone && f.timezone
                              ? ' 备用时区为 ' + f.timezone + '。'
                              : ''}
                          </Caption1>
                        </Card>
                        <Card appearance="outline" className="wide device">
                          <div className="between">
                            <Body1Strong>位置</Body1Strong>
                            <TabList
                              aria-label="位置模式"
                              size="small"
                              selectedValue={f.geo || 'native'}
                              onTabSelect={(_, data) => {
                                if (data.value !== (f.geo || 'native'))
                                  update({ geo: data.value === 'native' ? '' : data.value, geoAllow: false })
                              }}
                            >
                              {locationModes.map(([key, label]) => (
                                <Tab key={key} value={key || 'native'} data-a={'geo-' + (key || 'native')}>
                                  {label}
                                </Tab>
                              ))}
                            </TabList>
                          </div>
                          {sharesPosition && (
                            <RadioGroup
                              name="geoPermission"
                              aria-label="网站位置权限"
                              layout="horizontal"
                              value={f.geoAllow ? 'allow' : 'ask'}
                              onChange={(_, data) => update({ geoAllow: data.value === 'allow' })}
                            >
                              <Radio label="每次询问" value="ask" />
                              <Radio label="始终允许" value="allow" />
                            </RadioGroup>
                          )}
                          {f.geo === 'custom' && (
                            <div className="fields coordinates">
                              {positionFields.map(([key, label, min, max]) => {
                                const error = positionError(f[key], label, min, max)
                                return (
                                  <Field
                                    key={key}
                                    required
                                    label={label}
                                    validationState={error ? 'error' : 'none'}
                                    validationMessage={error}
                                    hint={key === 'accuracy' ? '默认 1000 米' : min + ' 至 ' + max}
                                  >
                                    <Input {...bind(key)} type="number" min={min} max={max} step="any" />
                                  </Field>
                                )
                              })}
                            </div>
                          )}
                          <Caption1>
                            {f.geo === 'ip'
                              ? '启动时通过 ipwho.is 获取出口 IP 的近似坐标，精度设为 25 公里。查询失败则禁止本次定位。'
                              : f.geo === 'custom'
                                ? '坐标使用十进制度数，南纬和西经填写负数。'
                                : f.geo === 'block'
                                  ? '拒绝网站的位置请求。语言与时区仍按上方选项独立设置。'
                                  : '沿用浏览器的位置服务和站点权限。授权后，网站可能获得真实位置。'}
                            {sharesPosition &&
                              (f.geoAllow
                                ? ' 允许网站直接读取所选位置。'
                                : ' 由浏览器询问，已保存的站点权限仍有效。')}
                          </Caption1>
                        </Card>

                        <Card className="wide device" appearance="outline">
                          <Field label="WebRTC 网络策略">
                            <Select
                              name="rtcMode"
                              value={rtc}
                              onChange={(e) =>
                                update({
                                  rtcPolicy: ['relay', 'off', 'udp'].includes(e.target.value)
                                    ? e.target.value
                                    : '',
                                  restrictRtc: e.target.value !== 'native',
                                })
                              }
                            >
                              {Object.entries(rtcModes).map(([key, label]) => (
                                <option key={key} value={key} disabled={bound && key === 'native'}>
                                  {label}
                                </option>
                              ))}
                            </Select>
                          </Field>
                          <Caption1>
                            {
                              {
                                tcp: '限制非代理 UDP。网站提供 TCP 或 TLS 中继时才可能通过代理通话。',
                                relay:
                                  '网页连接仅使用网站提供的 TURN 中继，保留非代理 UDP 限制。没有兼容中继的通话会失败。',
                                udp: '仅支持网页明确配置的同一公网 IPv4 的 TURN / UDP 3478。必须绑定支持 UDP 的节点。域名、TLS 和其他服务器不会替换或降级，不匹配将无法通话。',
                                off: '在网页和嵌入页禁用 WebRTC 连接接口，同时限制非代理 UDP。会影响通话，不是系统防火墙。',
                                native: '浏览器自行选择网络接口，可能暴露其他 IP。绑定节点后不可选。',
                              }[rtc]
                            }
                            {!bound && rtc !== 'native' && ' 当前未绑定节点，无法保证使用代理。'}
                          </Caption1>
                          {rtc === 'udp' && (
                            <Field label="网站使用的 TURN 服务公网 IPv4（非代理 IP）">
                              <Input {...bind('turnIp')} maxLength={15} placeholder="填写已确认的服务地址" />
                            </Field>
                          )}
                          {bound && rtc !== 'off' && (
                            <>
                              {check('probeUdp', '随 WebRTC 检测验证节点 UDP 转发')}
                              <Caption1>
                                通过本环境的 Xray 向 Google STUN 发送探测包。仅验证节点，不代表网页已使用
                                UDP。需开启网络和 WebRTC 检测。
                              </Caption1>
                            </>
                          )}
                        </Card>
                        <Card className="wide device" appearance="outline">
                          <div className="between">
                            <Body1Strong>本地端口保护</Body1Strong>
                            {check('portGuard', '限制网页访问本地端口')}
                          </div>
                          <Caption1>
                            限制页面及部分 Worker 对 localhost、回环地址和常见私网 IP 的 HTTP 与 HTTPS
                            请求。不解析域名，不替代防火墙，无法保证覆盖直接导航、WebSocket 或全部网络协议。
                          </Caption1>
                          {f.portGuard && (
                            <Field
                              label="允许访问的端口（可选）"
                              hint="逗号分隔，留空不设例外。例外适用于所有匹配地址，仍受浏览器局域网权限限制。"
                            >
                              <Input {...bind('portAllow')} maxLength={192} placeholder="例如 3000, 8080" />
                            </Field>
                          )}
                          {f.portGuard && f.portAllow && f.blockLan && (
                            <Caption1>已同时拒绝局域网和回环权限，例外端口仍可能无法访问。</Caption1>
                          )}
                        </Card>
                        <Card className="wide device" appearance="outline">
                          {check('skipNetwork', '暂停此环境的启动网络检测')}
                          <Caption1>
                            关闭自动出口、DNS 和 WebRTC 检测，仍可手动检测。语言、时区和位置的 IP 查询独立控制。
                            {!db.networkOptions.enabled ? '全局检测已关闭。' : ''}
                          </Caption1>
                        </Card>
                      </>
                    )}
                    {tab === 3 && (
                      <Accordion
                        className="wide folds"
                        multiple
                        collapsible
                        openItems={sections}
                        onToggle={(_, d) => setSections(d.openItems)}
                      >
                        {fold(
                          'device',
                          '设备与屏幕',
                          <>
                            {modern || legacy ? (
                              <Card appearance="outline" className="wide device">
                                <div className="between">
                                  <Body1Strong>设备指纹</Body1Strong>
                                  <Badge appearance="tint" color="brand">
                                    {edit && !f.rotate ? '已固定' : '见右侧预览'}
                                  </Badge>
                                </div>
                                <div className="fields">
                                  <Field label="逻辑处理器">
                                    <Select {...bind('cpu')}>
                                      {options([
                                        ['', '按环境随机固定'],
                                        ...(modern ? [['native', '真实 · 使用本机读数']] : []),
                                        ...db.threads.map(String),
                                      ])}
                                    </Select>
                                  </Field>
                                  {modern && (
                                    <>
                                      <Field label="屏幕分辨率 · CSS 像素">
                                        <Select {...bind('screen')}>
                                          {options([
                                            ['', '按环境随机固定'],
                                            ...db.screens.map((x) => [x, x.replace('x', ' × ')]),
                                          ])}
                                        </Select>
                                      </Field>
                                      <Field label="设备内存">
                                        <Select {...bind('ram')}>
                                          {options([
                                            ['', '随处理器分配'],
                                            ['native', '真实 · 使用本机读数'],
                                            ...db.memorySizes.map((x) => [x, x + ' GiB']),
                                          ])}
                                        </Select>
                                      </Field>
                                    </>
                                  )}
                                  {edit && (
                                    <div className="wide">
                                      <Caption1>从环境概要重新生成指纹。保存后保留网站数据。</Caption1>
                                    </div>
                                  )}
                                </div>
                                <Caption1>
                                  {legacy
                                    ? '旧版 Canvas 与字体扰动已停用。请复制为新环境并选择 Chromix 使用新功能。'
                                    : (f.blockCanvas ? '已限制读取，像素扰动停用。' : '') +
                                      (f.varyFonts
                                        ? '字体范围受限，部分文字可能缺字。'
                                        : '使用浏览器默认字体策略，网站可能识别更多本机字体。') +
                                      '屏幕和内存仅调整报告值，元素矩形保持原生。'}
                                </Caption1>
                              </Card>
                            ) : (
                              <MessageBar className="wide">
                                <MessageBarBody>
                                  {edit ? (
                                    '更换内核请复制为新环境。'
                                  ) : installed ? (
                                    <Link data-a="useFp" onClick={() => update({ engine: db.fpKey })}>
                                      选择 Chromix
                                    </Link>
                                  ) : (
                                    <Link onClick={() => setTab(0)}>前往基础设置下载 Chromix</Link>
                                  )}{' '}
                                  Chromix 支持单独设置屏幕、内存和字体范围。
                                </MessageBarBody>
                              </MessageBar>
                            )}
                            <Field label="设备缩放">
                              <Select {...bind('zoom')}>
                                {options([
                                  ['', '跟随系统'],
                                  ['1', '100%'],
                                  ['1.25', '125%'],
                                  ['1.5', '150%'],
                                  ['2', '200%'],
                                ])}
                              </Select>
                            </Field>
                            <Field
                              label="启动窗口尺寸"
                              hint={
                                modern
                                  ? f.maximize
                                    ? '最大化跟随实际桌面，可能超出所选屏幕。'
                                    : '启动时按环境可用区域限制窗口大小，不影响手动调整。'
                                  : undefined
                              }
                            >
                              <Select {...bind('size')} disabled={f.maximize}>
                                {options([
                                  ['', modern ? '适应可用区域' : '浏览器默认'],
                                  ...sizes.map((x) => [x, x.replace(',', ' × ')]),
                                ])}
                              </Select>
                            </Field>
                            {check('maximize', '启动时最大化')}
                          </>,
                        )}
                        {fold(
                          'gpu',
                          '图形与硬件加速',
                          <>
                            {!legacy && (
                              <Card appearance="outline" className="wide device">
                                <div className="between">
                                  <Body1Strong>图形与显示</Body1Strong>
                                  {modern && (
                                    <Button
                                      size="small"
                                      data-a="nativeGraphics"
                                      disabled={graphicsBlocked || !(f.warp || f.gpuModel || f.varyFonts)}
                                      onClick={() => update({ warp: false, gpuModel: '', varyFonts: false })}
                                    >
                                      恢复自动渲染与系统字体
                                    </Button>
                                  )}
                                </div>
                                <div className="fields">
                                  <Field label="WebGL 渲染方式">
                                    <Select
                                      name="webglMode"
                                      disabled={graphicsBlocked}
                                      value={f.gpuModel ? 'hardware' : f.warp ? 'warp' : ''}
                                      onChange={(e) =>
                                        update({
                                          warp: e.target.value === 'warp',
                                          gpuModel:
                                            e.target.value === 'hardware' ? gpuModels[0]?.name || '' : '',
                                        })
                                      }
                                    >
                                      {options([
                                        [
                                          '',
                                          graphicsBlocked ? '受现有图形限制控制' : '浏览器自动 · 优先硬件加速',
                                        ],
                                        ['warp', 'Windows WARP · 软件渲染'],
                                        ...(modern && (gpuModels.length || f.gpuModel)
                                          ? [['hardware', '硬件加速 · 自定义型号']]
                                          : []),
                                      ])}
                                    </Select>
                                  </Field>
                                  <Field label="色彩模式">
                                    <Select {...bind('colorProfile')}>{options(colorProfiles)}</Select>
                                  </Field>
                                  {webGPUField}
                                  {modern && (
                                    <Field label="WebGL 厂商与系列">
                                      <Select
                                        name="gpuFamily"
                                        disabled={graphicsBlocked || f.warp}
                                        value={hardware?.architecture || ''}
                                        onChange={(e) =>
                                          update({
                                            gpuModel:
                                              gpuModels.find((m) => m.architecture === e.target.value)?.name ||
                                              '',
                                          })
                                        }
                                      >
                                        <option value="">本机自动选择</option>
                                        {[...new Set(gpuModels.map((m) => m.architecture))].map((arch) => (
                                          <option key={arch} value={arch}>
                                            Google Inc. (NVIDIA) · {arch}
                                          </option>
                                        ))}
                                      </Select>
                                    </Field>
                                  )}
                                  {!!f.gpuModel && (
                                    <Field
                                      className="wide"
                                      label="WebGL 渲染器型号"
                                      hint={
                                        hardware
                                          ? '工作台在启动前检查 NVIDIA / ' +
                                            hardware.architecture +
                                            ' 是否匹配。'
                                          : '当前设备不支持此型号，请重新选择。'
                                      }
                                    >
                                      <Select {...bind('gpuModel')}>
                                        {!hardware && (
                                          <option value={f.gpuModel}>{f.gpuModel}（不可用）</option>
                                        )}
                                        {options(
                                          gpuModels
                                            .filter(
                                              (m) => !hardware || m.architecture === hardware.architecture,
                                            )
                                            .map((m) => m.name),
                                        )}
                                      </Select>
                                    </Field>
                                  )}
                                </div>
                                <Caption1>
                                  {graphicsBlocked
                                    ? '如需指定渲染方式，请先取消 WebGL、严格 3D 和禁用 GPU 的限制。'
                                    : f.gpuModel
                                      ? '使用本机 GPU 计算，只调整 WebGL 显示名称，不改变显存、驱动和硬件能力。'
                                      : f.warp
                                        ? 'WARP 使用 CPU 绘图，WebGL 将显示微软软件渲染器，复杂 3D 页面可能变慢。'
                                        : '由浏览器和驱动选择渲染路径，可能向网页公开本机显卡型号。可在内核实测中查看。'}
                                  {modern && !gpuModels.length
                                    ? '本机未识别到支持的 NVIDIA RTX 30、40 或 50 系列。'
                                    : ''}
                                  色深、色域和 HDR 联动设置，仅影响当前环境。
                                  {f.colorProfile === 'hdr10' ? '实际 HDR 显示取决于设备和系统。' : ''}
                                  {f.noWebGPU &&
                                    ' WebGPU 接口可能仍可见。请在实测页检查页面和 Worker 能否获得适配器。'}
                                </Caption1>
                              </Card>
                            )}
                            {legacy && webGPUField}
                            {legacy && check('nativeGpu', 'WebGL 渲染器', f.strictGL, false, true)}
                            <Field
                              label="硬件加速"
                              hint="开启时优先使用 GPU 光栅化。实际路径由驱动与内核决定。"
                            >
                              <Select
                                name="acceleration"
                                disabled={f.strictGL || fixedRenderer}
                                value={f.noGPU || f.strictGL ? 'off' : f.preferGPU ? 'on' : ''}
                                onChange={(e) =>
                                  update({
                                    noGPU: e.target.value === 'off',
                                    preferGPU: e.target.value === 'on',
                                  })
                                }
                              >
                                {options([
                                  ['', '浏览器默认'],
                                  ['on', '开启 · 优先硬件加速'],
                                  ['off', '关闭'],
                                ])}
                              </Select>
                            </Field>
                            {check(
                              'noGL',
                              '禁用页面 WebGL 与 WebGL 2',
                              f.strictGL || fixedRenderer,
                              f.strictGL,
                            )}
                            {check('strictGL', '严格限制 3D 渲染（含 Worker）', fixedRenderer)}
                            {!!f.gpuModel && (
                              <Caption1 className="wide">
                                当前使用硬件加速。若要禁用 GPU，请先在「设备与隐私」恢复默认渲染。
                              </Caption1>
                            )}
                            {f.warp && (
                              <Caption1 className="wide">
                                WARP 需要图形进程。若要禁用 GPU，请在「设备与隐私」先恢复默认渲染。
                              </Caption1>
                            )}
                            {f.strictGL && (
                              <Caption1 className="wide">
                                严格模式已强制关闭硬件加速，退出严格模式后恢复原选择。
                              </Caption1>
                            )}
                          </>,
                        )}
                        {fold(
                          'canvas',
                          'Canvas、字体与音频',
                          <>
                            <Card className="wide device" appearance="outline">
                              <Field label="Canvas 保护">
                                <Select
                                  name="canvasMode"
                                  value={canvas}
                                  onChange={(e) =>
                                    update({
                                      blockCanvas: e.target.value === 'block',
                                      varyCanvas: e.target.value === 'noise',
                                      canvasFrames: e.target.value === 'frames',
                                    })
                                  }
                                >
                                  {options(
                                    Object.entries(canvasModes).filter(([key]) => modern || key !== 'noise'),
                                  )}
                                </Select>
                              </Field>
                              <Caption1>
                                {
                                  {
                                    native: '保留原始像素。网站可以读取设备的绘图特征。',
                                    frames:
                                      '保留主页面与同源嵌入页的原始图像。限制跨源嵌入页常用的像素读取与导出接口，不覆盖独立 Worker 或主页面加载的第三方脚本。',
                                    noise:
                                      'Chromix 使用环境种子扰动像素。读取与导出的图像可能有色差，精确编辑图片时可选平衡或原生。',
                                    block: '由内核限制像素读取与图片导出，可能影响图片编辑、截图和验证组件。',
                                  }[canvas]
                                }
                              </Caption1>
                              {canvas === 'frames' && (
                                <Field
                                  label="可信嵌入页域名（可选）"
                                  hint="仅允许精确匹配的 HTTPS 默认端口。每行一个域名，最多 20 个。此列表会随环境配置导出。"
                                >
                                  <Textarea
                                    {...bind('canvasAllow')}
                                    rows={2}
                                    maxLength={2048}
                                    placeholder="editor.example.com"
                                  />
                                </Field>
                              )}
                            </Card>
                            {modern && check('varyFonts', '限制页面与 Worker 可用字体')}
                            {supports && check('nativeAudio', '音频隔离', false, false, true)}
                            {legacy && check('nativeRects', '元素矩形', false, false, true)}
                          </>,
                        )}
                        {fold(
                          'permissions',
                          '网站权限与隐私偏好',
                          <>
                            <div className="wide between">
                              <Body1Strong>内核隐私控制</Body1Strong>
                              <div className="line">
                                {[true, false].map((on) => (
                                  <Button
                                    key={String(on)}
                                    size="small"
                                    data-a={on ? 'privacyOn' : 'privacyOff'}
                                    onClick={() =>
                                      update({
                                        ...Object.fromEntries(restrictions.map((k) => [k, on])),
                                        ...(on ? { warp: false, gpuModel: '', canvasFrames: false } : {}),
                                      })
                                    }
                                  >
                                    {on ? '开启六项限制' : '取消六项限制'}
                                  </Button>
                                ))}
                              </div>
                            </div>
                            {check('blockCamera', '禁止网站访问摄像头')}
                            {check('blockMic', '禁止网站访问麦克风')}
                            {check('blockLan', '拒绝局域网及回环网络权限')}
                            <Caption1 className="wide">
                              以上三项独立生效，未勾选时沿用浏览器权限。网络限制只作用于内核管理的网页权限，不替代防火墙。不支持所选限制时将取消启动。
                            </Caption1>
                            {check('blockDevices', '关闭 USB、蓝牙、HID、串口')}
                            {check('blockXR', '关闭 WebXR 与投屏接口')}
                            {check('reduceMotion', '偏好减少动态效果')}
                            <Caption1 className="wide">
                              严格模式会关闭 GPU 加速和软件 3D
                              渲染，可能影响绘图、视频和地图。绑定代理时强制限制 WebRTC 非代理
                              UDP。保存后可在环境菜单打开内核实测页。
                            </Caption1>
                            <Field label="Do Not Track" hint="向网站表达不希望被跟踪的偏好，网站可能忽略。">
                              <Select {...bind('dnt')}>
                                {options([
                                  ['', '浏览器默认'],
                                  ['on', '开启 · 发送 DNT: 1'],
                                  ['off', '关闭 · 不发送'],
                                ])}
                              </Select>
                            </Field>
                          </>,
                        )}
                        {supports &&
                          !many &&
                          fold(
                            'local',
                            '本地设备记录',
                            <>
                              {' '}
                              <Field label="设备名称 · 本地记录">
                                <Input
                                  {...bind('localName')}
                                  maxLength={31}
                                  placeholder={draft?.localName ? '自动分配' : draft?.deviceName || '自动分配'}
                                />
                              </Field>
                              <Field label="MAC 地址 · 本地记录">
                                <Input
                                  {...bind('localMac')}
                                  maxLength={17}
                                  placeholder={draft?.localMac ? '自动分配' : draft?.mac || '自动分配'}
                                />
                              </Field>
                              <Caption1 className="wide">
                                留空时自动分配。手填值在重新生成时保留，仅本机记录，不写入系统或网页，也不随配置导出。
                              </Caption1>
                            </>,
                          )}
                      </Accordion>
                    )}
                    {tab === 4 && (
                      <>
                        <div className="wide">
                          {check('restoreTabs', '下次打开时恢复上次未关闭的网页标签')}
                          <Caption1>
                            按环境独立恢复普通 HTTP 和 HTTPS
                            网页。首次打开或无可恢复网页时使用下方启动页。关闭此选项后，每次都使用启动页。
                          </Caption1>
                        </div>
                        <Field
                          className="wide"
                          label="启动标签页"
                          validationState={urls.error ? 'error' : 'none'}
                          validationMessage={urls.error}
                          hint="每行一个网址，省略协议时使用 HTTPS。最多 12 个，自动去重。"
                        >
                          <Textarea {...bind('urls')} rows={7} placeholder="https://example.org" />
                        </Field>
                        <Field className="wide" label={f.restoreTabs ? '无可恢复标签时的启动方式' : '启动方式'}>
                          <Select {...bind('start')}>
                            {options([
                              ['default', '打开标签页，未填写时打开检测页'],
                              ['inspect', '先打开检测页，再打开标签页'],
                              ['blank', '打开标签页，未填写时打开空白页'],
                            ])}
                          </Select>
                        </Field>
                        {check('mute', '启动时静音')}
                        <Card className="wide device" appearance="outline">
                          <div className="between">
                            <Body1Strong>浏览器启动参数</Body1Strong>
                            <Button
                              size="small"
                              disabled={!f.launchOptions}
                              onClick={() => update({ launchOptions: '' })}
                            >
                              清空参数
                            </Button>
                          </div>
                          <Caption1>
                            仅允许下列参数，不能覆盖代理、数据目录、调试或安全策略。部分参数可能因内核版本而被忽略。
                          </Caption1>
                          <div className="fields">
                            {(db.launchSwitches || []).map((s) => (
                              <Checkbox
                                key={s}
                                label={launchLabels[s] || s}
                                title={s}
                                checked={selectedOptions.includes(s)}
                                onChange={(_, d) =>
                                  update({
                                    launchOptions: (d.checked
                                      ? [...selectedOptions, s]
                                      : selectedOptions.filter((x) => x !== s)
                                    ).join('\n'),
                                  })
                                }
                              />
                            ))}
                          </div>
                          <Field label="已选参数 · 每行一个">
                            <Textarea
                              {...bind('launchOptions')}
                              maxLength={1024}
                              rows={3}
                              placeholder="--disable-notifications"
                            />
                          </Field>
                        </Card>
                        <MessageBar className="wide">
                          <MessageBarBody>
                            每个环境独立保存浏览数据。复制配置和套用模板均不会复制 Cookie 或登录状态。
                          </MessageBarBody>
                        </MessageBar>
                      </>
                    )}
                  </section>
                  <aside className="summary">
                    <div className="between">
                      <Subtitle2>环境概要</Subtitle2>
                      <Badge
                        appearance="tint"
                        color={conflict || previewError ? 'danger' : problems.length ? 'warning' : 'success'}
                        icon={!problems.length && !previewError ? <ShieldCheckmark20Regular /> : undefined}
                      >
                        {conflict || previewError ? '需修正' : problems.length ? '有提醒' : '配置无冲突'}
                      </Badge>
                    </div>
                    {previewError && (
                      <MessageBar intent="error">
                        <MessageBarBody>{previewError}</MessageBarBody>
                      </MessageBar>
                    )}
                    {problems.map((p) => (
                      <MessageBar key={p.text} intent={p.block ? 'error' : 'warning'}>
                        <MessageBarBody>
                          {p.text} <Link onClick={() => showProblem(p)}>查看</Link>
                        </MessageBarBody>
                      </MessageBar>
                    ))}
                    <div className="engineLine">
                      <Link onClick={() => jump('浏览器')}>
                        {values['浏览器']} · {values['版本']}
                      </Link>
                      {engine?.pinned && (
                        <Tooltip content={engineAdvice(engine, db.choices)} relationship="description">
                          <Badge appearance="tint" color="warning" tabIndex={0}>
                            固定版
                          </Badge>
                        </Tooltip>
                      )}
                    </div>
                    {many && names.length > 0 && (
                      <Select
                        aria-label="选择预览环境"
                        value={selected}
                        onChange={(e) => setIndex(Number(e.target.value))}
                      >
                        {options(names.map((name, i) => [i, i + 1 + ' · ' + name]))}
                      </Select>
                    )}
                    <div className="draft" aria-live="polite">
                      {groups.map(([title, keys], i) => (
                        <div className="summaryGroup" key={title}>
                          <div className="between">
                            <Body1Strong>{title}</Body1Strong>
                            {i === 1 && supports && (
                              <div className="line">
                                {previous && (
                                  <Button
                                    size="small"
                                    appearance="subtle"
                                    data-a="undoDraft"
                                    disabled={busy || generating}
                                    onClick={resetDraft}
                                  >
                                    撤销
                                  </Button>
                                )}
                                <Button
                                  size="small"
                                  appearance="outline"
                                  icon={<ArrowReset20Regular />}
                                  data-a="generate"
                                  disabled={busy || generating}
                                  onClick={generate}
                                >
                                  {generating ? '生成中' : many ? '重新生成整批' : '生成新指纹'}
                                </Button>
                              </div>
                            )}
                          </div>
                          <dl>{keys.map(detail)}</dl>
                        </div>
                      ))}
                      {supports && (
                        <>
                          <Body1Strong>本地设备记录</Body1Strong>
                          <dl>{['设备名称', 'MAC 地址', '指纹编号'].map(detail)}</dl>
                          <Caption1>名称与 MAC 仅作本机记录。手动参数保持不变。</Caption1>
                        </>
                      )}
                    </div>
                    <Accordion collapsible>
                      <AccordionItem value="more">
                        <AccordionHeader>更多参数</AccordionHeader>
                        <AccordionPanel>
                          <dl>{more.map(detail)}</dl>
                        </AccordionPanel>
                      </AccordionItem>
                    </Accordion>
                    {engine?.pinned && (
                      <MessageBar intent="warning">
                        <MessageBarBody>{engineAdvice(engine, db.choices)}</MessageBarBody>
                      </MessageBar>
                    )}
                    <Caption1>
                      {network}
                      {usesIP ? ' 启动时通过 ipwho.is 查询地区。' : ''}
                    </Caption1>
                  </aside>
                </div>
              )}
            </DialogContent>
            <DialogActions fluid>
              <div className="panelFooter">
                {error && (
                  <MessageBar intent="error">
                    <MessageBarBody>{error}</MessageBarBody>
                  </MessageBar>
                )}
                {!previewing && !error && (
                  <Button
                    appearance="subtle"
                    data-a="daily"
                    disabled={busy || defaults}
                    icon={<ArrowReset20Regular />}
                    onClick={() => template('daily')}
                  >
                    恢复推荐设置
                  </Button>
                )}
                <div className="line">
                  {previewing && (
                    <Button
                      disabled={busy}
                      onClick={() => {
                        setPreviewing(false)
                        setError('')
                      }}
                    >
                      返回修改
                    </Button>
                  )}
                  <Button data-a="cancel" disabled={busy} onClick={() => show(null)}>
                    取消
                  </Button>
                  <Button
                    type="submit"
                    appearance={edit || many ? 'primary' : 'secondary'}
                    disabled={locked}
                    icon={busy ? <Spinner size="tiny" /> : null}
                  >
                    {edit
                      ? '保存修改'
                      : many
                        ? previewing
                          ? '确认创建 ' + plan.length + ' 个环境'
                          : '预览并分配代理'
                        : '创建环境'}
                  </Button>
                  {!edit && !many && (
                    <Menu positioning="above-end">
                      <MenuTrigger disableButtonEnhancement>
                        {(props) => (
                          <SplitButton
                            appearance="primary"
                            icon={<Play20Regular />}
                            disabled={locked}
                            menuButton={{ ...props, 'aria-label': '更多创建选项', type: 'button' }}
                            primaryActionButton={{
                              type: 'button',
                              'data-a': 'saveOpen',
                              onClick: (e) => save(e, 'open'),
                            }}
                          >
                            创建并启动
                          </SplitButton>
                        )}
                      </MenuTrigger>
                      <MenuPopover>
                        <MenuList>
                          <MenuItem data-a="saveInspect" onClick={(e) => save(e, 'inspect')}>
                            创建并打开环境诊断
                          </MenuItem>
                          <MenuItem data-a="saveAgain" onClick={(e) => save(e, 'again')}>
                            创建并继续新建
                          </MenuItem>
                        </MenuList>
                      </MenuPopover>
                    </Menu>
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
