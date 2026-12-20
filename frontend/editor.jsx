import { useEffect, useState } from 'react'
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
  MessageBarTitle,
  Spinner,
  ProgressBar,
  Card,
  Divider,
} from '@fluentui/react-components'
import {
  Dismiss20Regular,
  ArrowDownload20Regular,
  ArrowReset20Regular,
  CheckmarkCircle20Regular,
  Globe20Regular,
  WindowMultiple20Regular,
  ShieldTask20Regular,
  Options20Regular,
  WindowNew20Regular,
} from '@fluentui/react-icons'
import {
  initialForm,
  prepare,
  pages,
  daily,
  restrictions,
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

const tabs = [
  ['基础设置', WindowMultiple20Regular],
  ['代理信息', Globe20Regular],
  ['平台与标签页', WindowNew20Regular],
  ['指纹与隐私', ShieldTask20Regular],
  ['高级设置', Options20Regular],
]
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
  const [catalog, setCatalog] = useState(''),
    [progress, setProgress] = useState(''),
    [status, setStatus] = useState('')
  const many = mode === 'many',
    edit = mode === 'edit'
  const title = { edit: '编辑环境', copy: '复制环境配置', many: '批量新建环境', new: '新建环境' }[mode]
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
      if (next.engine !== db.fpKey || next.warp) next.gpuModel = ''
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
  const node = db.nodes.find((n) => n.id === f.proxy)
  const recommended = {
    ...daily,
    ...graphicsDefaults(f.engine, db),
    ipLang: true,
    ...(modern ? { varyCanvas: true, varyFonts: true, nativeAudio: false } : {}),
    ...(modern || legacy ? { ipZone: true, timezone: '' } : {}),
  }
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
  const supports = modern || legacy
  const [batch, setBatch] = useState([])
  const [previous, setPrevious] = useState(null)
  const [index, setIndex] = useState(0)
  const [generating, setGenerating] = useState(false)
  const [previewError, setPreviewError] = useState('')
  const names = many ? f.names.split('\n').map(x => x.trim()).filter(Boolean).slice(0,200) : []
  const selected = Math.min(index, Math.max(0, names.length - 1))
  const draft = batch[selected] || (edit ? source : null)
  const rows = supports ? previewRows(f, db, draft) : []
  const before = previous || (edit ? { form: source, drafts: [source] } : null)
  const prior = before && supports && before.drafts[selected] ? Object.fromEntries(previewRows(before.form, db, before.drafts[selected])) : {}
  const problems = review(f, db)
  const conflict = problems.find(x => x.block)
  async function generate() {
    if (generating) return
    setGenerating(true)
    setPreviewError('')
    try {
      const { items } = await rpc('preview', { count: many ? 200 : 1 })
      setPrevious({ form: f, drafts: batch.length ? batch : draft ? [source] : items })
      setBatch(items)
      if (edit) update({rotate: true})
      setError('')
    } catch (e) {
      setPreviewError(e.message)
    } finally { setGenerating(false) }
  }
  useEffect(() => {
    if (supports && !edit && !batch.length) generate()
  }, [supports])
  function resetDraft() {
    setBatch([])
    setPrevious(null)
    update({ rotate: false })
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
    const engine = db.choices.find(c => c.key === f.engine)
    const modern = f.engine === db.fpKey, legacy = f.engine === db.legacyKey
    const inline = f.proxy === 'inline', system = f.proxy === 'system', bound = !system && !!f.proxy
    const sharesPosition = f.geo === 'custom' || f.geo === 'ip'
    const hardware = gpuModels.find(m => m.name === f.gpuModel)
    const colorLabel = colorProfiles.find(([key]) => key === f.colorProfile)?.[1]
    const node = db.nodes.find(n => n.id === f.proxy)
    const urls = pages(f.urls)
    return [
      ['浏览器', engine?.title || '不可用'],
      ['版本', engine?.version || '—'],
      ['分组', f.group || '未分组'],
      ['代理', inline ? f.nodeName || '新代理' : node?.name || (system ? '跟随系统' : '直连')],
      ['启动页', urls.error ? '请检查网址' : urls.urls.length + ' 个网址'],
      ['语言', f.ipLang ? '跟随出口 IP' : f.lang || '跟随浏览器'],
      ['时区', modern || legacy ? (f.ipZone ? '跟随出口 IP' : f.timezone || '跟随系统') : '跟随系统'],
      [
        '位置',
        locationModes.find(([mode]) => mode === f.geo)?.[1] +
          (sharesPosition ? (f.geoAllow ? ' · 始终允许' : ' · 每次询问') : ''),
      ],
      ['窗口', f.maximize ? '最大化' : f.size.replace(',', ' × ') || (modern ? '适应可用区域' : '浏览器默认')],
      ...(modern ? [['字体', f.varyFonts ? '统一范围' : '系统字体']] : []),
      ...(modern || legacy ? [['音频', f.nativeAudio ? '浏览器默认' : '隔离渲染']] : []),
      ['摄像头', f.blockCamera ? '禁止' : '浏览器权限'],
      ['麦克风', f.blockMic ? '禁止' : '浏览器权限'],
      ['本地网络', f.blockLan ? '限制局域网和回环' : '浏览器权限'],
      ['WebRTC', bound || f.restrictRtc ? '限制非代理 UDP' : '浏览器默认'],
      [
        'WebGL',
        f.gpuModel || (f.warp ? 'Windows WARP' : f.strictGL ? '严格限制' : f.noGL ? '限制页面' : '浏览器默认'),
      ],
      ...(hardware ? [['WebGPU 架构要求', hardware.architecture]] : []),
      ...(!legacy ? [['色彩', colorLabel]] : []),
      ['Canvas', f.blockCanvas ? '禁止读取' : modern && f.varyCanvas ? '像素扰动' : '浏览器默认'],
      [
        '关闭的接口',
        [f.blockDevices ? '外设' : '', f.blockXR ? 'XR / 投屏' : ''].filter(Boolean).join('、') || '无',
      ],
    ]
  }
  const facts = describe(f)
  const oldFacts = edit ? Object.fromEntries(describe(initialForm(db, source, mode, group))) : {}
  function save(e) {
    e.preventDefault()
    if (busy || (supports && (generating || !draft))) return
    if (conflict) { setTab(conflict.tab); setError(conflict.text); return }
    if ((many && !f.names.trim()) || (edit && !f.name.trim())) {
      setTab(0)
      setError('请填写环境名称。')
      return
    }
    if (f.requireProxy && !bound) {
      setTab(1)
      setError('请先选择代理节点，或关闭「仅限绑定代理」。')
      return
    }
    if (inline && !f.link.trim()) {
      setTab(1)
      setError('请先填写代理链接。')
      return
    }
    if (urls.error) {
      setTab(2)
      setError(urls.error)
      return
    }
    try {
      const [op, data] = prepare(f, mode, db)
      if (supports && batch.length) data.tickets = batch.slice(0, many ? data.items.length : 1).map(x => x.key)
      act(op, data, edit ? null : { view: 'env' })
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
        setCatalog('')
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
  function template(id) {
    const p = active.find((x) => x.id === id)
    const patch = { template: id }
    if (p) {
      for (const name of ['group', 'tags', ...Object.keys(daily)]) patch[name] = p[name]
      for (const key of ['blockCamera','blockMic','blockLan']) patch[key] = !!p[key]
      patch.ipLang = !!p.ipLang
      Object.assign(patch, {
        geo: p.geo,
        geoAllow: p.geoAllow,
        latitude: p.latitude || '0',
        longitude: p.longitude || '0',
        accuracy: p.accuracy || '1000',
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
    }
    update(patch)
  }
  return (
    <Dialog
      open
      onOpenChange={(_, d) => {
        if (!d.open) show(null)
      }}
    >
      <DialogSurface className="editor" data-dialog={mode}>
        <form onSubmit={save} autoComplete="off">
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
              <TabList aria-label="环境设置" selectedValue={tab} onTabSelect={(_, d) => setTab(d.value)}>
                {tabs.map(([label, Icon], i) => (
                  <Tab data-step={i} key={label} value={i} icon={<Icon />}>
                    {label}
                  </Tab>
                ))}
              </TabList>
              <div className="editorBody">
                <section role="tabpanel" key={tab} aria-label={tabs[tab][0]} className="fields">
                  {tab === 0 && (
                    <>
                      <MessageBar
                        className="wide preset"
                        intent="info"
                        layout="multiline"
                        icon={<CheckmarkCircle20Regular />}
                      >
                        <MessageBarBody>
                          <MessageBarTitle>{defaults ? '日常显示与隐私偏好' : '自定义设置'}</MessageBarTitle>
                          {defaults
                            ? modern
                              ? '限制外设、XR 和投屏，使用 WARP 软件渲染与 sRGB。'
                              : '限制外设、XR 和投屏，保留绘图与硬件加速。'
                            : '恢复显示、隐私和启动偏好，保留位置设置、浏览器、代理及网址。'}
                        </MessageBarBody>
                        <Button
                          icon={<ArrowReset20Regular />}
                          disabled={defaults}
                          data-a="daily"
                          size="small"
                          onClick={() => update(recommended)}
                        >
                          恢复推荐
                        </Button>
                      </MessageBar>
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
                        <Field className="wide" label="环境名称" required={edit}>
                          <Input {...bind('name')} maxLength={100} placeholder="留空则自动编号" />
                        </Field>
                      )}
                      <Field
                        className="wide"
                        label="浏览器及版本"
                        hint={
                          !engine
                            ? '当前版本缺失，请先恢复。'
                            : edit
                              ? '更换内核请复制为新环境。'
                              : engine.pinned
                                ? modern
                                  ? 'Chromix 是第三方固定版，不自动更新，仅建议用于可信站点测试。'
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
                      {!edit && (
                        <div className="wide downloads">
                          <Button
                            size="small"
                            disabled={busy}
                            icon={<ArrowDownload20Regular />}
                            onClick={() =>
                              run(async () => {
                                const { version } = await rpc('catalog')
                                const exists = db.choices.some((c) => c.key === 'CFT ' + version)
                                setCatalog(exists ? '' : version)
                                setStatus(exists ? '稳定版 ' + version + ' 已安装' : '')
                              })
                            }
                          >
                            检查独立版
                          </Button>
                          {catalog && (
                            <Button size="small" disabled={busy} onClick={() => install(catalog)}>
                              下载 Chrome for Testing {catalog} · 约 210 MB
                            </Button>
                          )}
                          {!installed && (
                            <Button size="small" disabled={busy} onClick={() => install(db.fpKey)}>
                              下载第三方 Chromix · 约 207 MB
                            </Button>
                          )}
                          <Caption1>
                            {progress || status || '从 Google 查询 Chrome for Testing 稳定版'}
                          </Caption1>
                          {progress && <ProgressBar aria-label="内核下载中" />}
                        </div>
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
                      <Field label="标签">
                        <Input {...bind('tags')} maxLength={128} placeholder="多个标签用逗号分隔" />
                      </Field>
                      <Field className="wide" label="备注">
                        <Textarea {...bind('note')} maxLength={2000} rows={3} placeholder="仅保存在本机" />
                      </Field>
                    </>
                  )}
                  {tab === 1 && (
                    <>
                      <Field className="wide" label="连接方式">
                        <Select
                          name="proxy"
                          value={f.proxy}
                          disabled={busy}
                          onChange={(e) => {
                            update({ proxy: e.target.value })
                            setCheck('')
                          }}
                        >
                          {options([
                            ['system', '跟随系统 · 可能直连'],
                            ['', '直连 · 跳过系统代理'],
                            ...db.nodes.map((n) => [n.id, n.name + ' · ' + n.kind]),
                            ['inline', '＋ 添加并绑定新代理'],
                          ])}
                        </Select>
                      </Field>
                      <div className="wide">
                        {check('requireProxy', '仅限绑定代理')}
                        <Caption1>
                          开启后，未绑定节点将无法保存或启动。节点中断时不会改用直连。此设置仅作用于当前环境。
                        </Caption1>
                      </div>
                      {inline && (
                        <>
                          <Field className="wide" label="代理名称">
                            <Input
                              {...bind('nodeName')}
                              maxLength={80}
                              placeholder="留空使用节点备注或地址"
                            />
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
                              }}
                              placeholder="粘贴单条节点分享链接"
                            />
                          </Field>
                        </>
                      )}
                      {bound && (
                        <div className="wide line">
                          <Button disabled={busy} onClick={checkNode}>
                            {checking ? '校验中…' : '本地校验'}
                          </Button>
                          <Caption1>{checkResult || '仅校验配置及本地握手，不测试远端。'}</Caption1>
                        </div>
                      )}
                      <MessageBar className="wide" intent={bound ? 'info' : 'warning'}>
                        <MessageBarBody>{network}</MessageBarBody>
                      </MessageBar>
                    </>
                  )}
                  {tab === 2 && (
                    <>
                      <Field label="平台名称">
                        <Input {...bind('platform')} maxLength={100} placeholder="例如 项目后台" />
                      </Field>
                      <Field label="账号别名">
                        <Input {...bind('alias')} maxLength={100} placeholder="仅用于搜索" />
                      </Field>
                      <Field
                        className="wide"
                        label="启动标签页"
                        validationState={urls.error ? 'error' : 'none'}
                        validationMessage={urls.error}
                        hint="每行一个网址，省略协议时使用 HTTPS。最多 12 个，自动去重。"
                      >
                        <Textarea {...bind('urls')} rows={7} placeholder="https://example.org" />
                      </Field>
                    </>
                  )}
                  {tab === 3 && (
                    <>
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
                      {!legacy && (
                        <Card appearance="outline" className="wide device">
                          <div className="between">
                            <Body1Strong>图形与显示</Body1Strong>
                            <Button
                              size="small"
                              data-a="protectGraphics"
                              disabled={graphicsBlocked || (f.warp && f.colorProfile === 'srgb')}
                              onClick={() => update({ warp: true, colorProfile: 'srgb' })}
                            >
                              使用 WARP 和 sRGB
                            </Button>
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
                                    gpuModel: e.target.value === 'hardware' ? gpuModels[0]?.name || '' : '',
                                  })
                                }
                              >
                                {options([
                                  ['', graphicsBlocked ? '受现有图形限制控制' : '浏览器默认'],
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
                            {!!f.gpuModel && (
                              <Field
                                className="wide"
                                label="WebGL 显卡型号"
                                hint={
                                  hardware
                                    ? 'WebGPU 保留本机信息，启动前检查 NVIDIA / ' +
                                      hardware.architecture +
                                      ' 是否匹配。'
                                    : '当前设备不支持此型号，请重新选择。'
                                }
                              >
                                <Select {...bind('gpuModel')}>
                                  {!hardware && <option value={f.gpuModel}>{f.gpuModel}（不可用）</option>}
                                  {options(gpuModels.map((m) => m.name))}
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
                                  : '默认渲染可能显示本机显卡型号。'}
                            {modern && !gpuModels.length
                              ? '本机未识别到支持的 NVIDIA RTX 30、40 或 50 系列。'
                              : ''}
                            色深、色域和 HDR 联动设置，仅影响当前环境。
                            {f.colorProfile === 'hdr10' ? '实际 HDR 显示取决于设备和系统。' : ''}
                          </Caption1>
                        </Card>
                      )}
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
                                {options([['', '按环境随机固定'], ...db.threads.map(String)])}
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
                                      ...db.memorySizes.map((x) => [x, x + ' GiB']),
                                    ])}
                                  </Select>
                                </Field>
                                {check('varyCanvas', 'Canvas 像素扰动', f.blockCanvas)}
                                {check('varyFonts', '统一页面与 Worker 字体范围')}
                              </>
                            )}
                            {check('nativeAudio', '音频隔离', false, false, true)}
                            {legacy && check('nativeGpu', 'WebGL 渲染器', f.strictGL, false, true)}
                            {legacy && check('nativeRects', '元素矩形', false, false, true)}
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
                                (f.varyFonts ? '字体范围受限，部分文字可能缺字。' : '') +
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
                                  ...(on ? { warp: false, gpuModel: '' } : {}),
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
                      <Caption1 className="wide">以上三项独立生效，未勾选时沿用浏览器权限。网络限制只作用于内核管理的网页权限，不替代防火墙。不支持所选限制时将取消启动。</Caption1>
                      {check('blockCanvas', '限制 Canvas 读取与导出')}
                      {check('noGL', '禁用页面 WebGL 与 WebGL 2', f.strictGL || fixedRenderer, f.strictGL)}
                      {check('strictGL', '严格限制 3D 渲染（含 Worker）', fixedRenderer)}
                      {check('blockDevices', '关闭 USB、蓝牙、HID、串口')}
                      {check('blockXR', '关闭 WebXR 与投屏接口')}
                      {check('reduceMotion', '偏好减少动态效果')}
                      {check('restrictRtc', '限制 WebRTC 非代理 UDP', bound, bound)}
                      <Caption1 className="wide">
                        严格模式会关闭 GPU 加速和软件 3D 渲染，可能影响绘图、视频和地图。绑定代理时强制限制
                        WebRTC 非代理 UDP。保存后可在环境菜单打开内核实测页。
                      </Caption1>
                    </>
                  )}
                  {tab === 4 && (
                    <>
                      <Field className="wide" label="启动方式">
                        <Select {...bind('start')}>
                          {options([
                            ['default', '打开标签页，未填写时打开检测页'],
                            ['inspect', '先打开检测页，再打开标签页'],
                            ['blank', '打开标签页，未填写时打开空白页'],
                          ])}
                        </Select>
                      </Field>
                      {check('mute', '启动时静音')}
                      {check('noGPU', '禁用 GPU 硬件加速', f.strictGL || fixedRenderer, f.strictGL)}
                      {!!f.gpuModel && (
                        <Caption1 className="wide">
                          当前使用硬件加速。若要禁用 GPU，请先在「指纹与隐私」恢复默认渲染。
                        </Caption1>
                      )}
                      {f.warp && (
                        <Caption1 className="wide">
                          WARP 需要图形进程。若要禁用 GPU，请在「指纹与隐私」先恢复默认渲染。
                        </Caption1>
                      )}
                      {f.strictGL && (
                        <Caption1 className="wide">
                          严格模式已强制关闭硬件加速，退出严格模式后恢复原选择。
                        </Caption1>
                      )}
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
                    {supports && <Button type="button" size="small" appearance="primary" icon={<ArrowReset20Regular />}
                      data-a="generate" disabled={busy || generating} onClick={generate}>
                      {generating ? '生成中' : '生成新指纹'}
                    </Button>}
                  </div>
                  {supports && (
                    <>
                      {many && names.length > 0 && <Select aria-label="选择预览环境" value={selected}
                        onChange={e => setIndex(Number(e.target.value))}>
                        {options(names.map((name,i) => [i, (i+1)+' · '+name]))}
                      </Select>}
                      {previewError && <MessageBar intent="error"><MessageBarBody>{previewError}</MessageBarBody></MessageBar>}
                      <dl className="draft" aria-live="polite">
                        {rows.map(([k,v]) => {
                          const changed = prior[k] && prior[k] !== v
                          return <div key={k} className={changed ? 'changed' : ''}>
                            <dt>{k}</dt><dd>{changed && <del>{prior[k]}</del>}<span data-preview={k}>{v}</span></dd>
                          </div>
                        })}
                      </dl>
                      <Caption1>名称和 MAC 仅作本地模拟。手动参数保持不变。{many ? '生成会更新整批。' : ''}</Caption1>
                      {edit && f.rotate && <Button type="button" size="small" appearance="subtle" data-a="undoDraft" onClick={resetDraft}>撤销生成</Button>}
                    </>
                  )}
                  {problems.map(({ tab, text, block }) => <MessageBar layout="multiline" key={text} intent={block ? 'error' : 'warning'}>
                    <MessageBarBody>{text} <Link onClick={() => setTab(tab)}>查看</Link></MessageBarBody>
                  </MessageBar>)}
                  <Divider />
                  {!!active.length && (
                    <>
                      <Field label="复用已有环境设置" hint="仅套用分组、标签、隐私与启动偏好。">
                        <Select name="template" value={f.template} onChange={(e) => template(e.target.value)}>
                          {options([
                            ['', '选择环境作为模板'],
                            ...active.map((p) => [p.id, '#' + p.number + ' ' + p.name]),
                          ])}
                        </Select>
                      </Field>
                      <Divider />
                    </>
                  )}
                  {engine?.pinned && (
                    <MessageBar intent="warning" layout="multiline">
                      <MessageBarBody>{engineAdvice(engine, db.choices)}</MessageBarBody>
                    </MessageBar>
                  )}
                  <dl>
                    {facts.map(([k, v]) => (
                      <div key={k} className={oldFacts[k] && oldFacts[k] !== v ? 'changed' : ''}>
                        <dt>{k}</dt>
                        <dd>{oldFacts[k] && oldFacts[k] !== v && <del>{oldFacts[k]}</del>}<span>{v}</span></dd>
                      </div>
                    ))}
                  </dl>
                  <MessageBar layout="multiline">
                    <MessageBarBody>
                      {many
                        ? '将创建 ' + f.names.split('\n').filter((s) => s.trim()).length + ' 个环境。'
                        : ''}
                      {network}
                      {usesIP ? ' 启动时 ipwho.is 可见出口 IP。可在「指纹与隐私」关闭。' : ''}
                      {f.requireProxy ? ' 已锁定绑定代理。' : ''}
                    </MessageBarBody>
                  </MessageBar>
                </aside>
              </div>
            </DialogContent>
            <DialogActions fluid>
              <div className="panelFooter">
                {error && (
                  <MessageBar intent="error">
                    <MessageBarBody>{error}</MessageBarBody>
                  </MessageBar>
                )}
                <div className="line">
                  <Button data-a="cancel" disabled={busy} onClick={() => show(null)}>
                    取消
                  </Button>
                  <Button
                    type="submit"
                    appearance="primary"
                    disabled={busy || !engine || (supports && (generating || !draft))}
                    icon={busy ? <Spinner size="tiny" /> : null}
                  >
                    {edit ? '保存修改' : many ? '批量创建' : '创建环境'}
                  </Button>
                </div>
              </div>
            </DialogActions>
          </DialogBody>
        </form>
      </DialogSurface>
    </Dialog>
  )
}
