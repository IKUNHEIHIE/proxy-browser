export const daily = {
  lang: '',
  size: '',
  zoom: '',
  maximize: false,
  start: 'default',
  mute: false,
  noGPU: false,
  blockDevices: true,
  blockXR: true,
  restrictRtc: true,
  blockCanvas: false,
  noGL: false,
  strictGL: false,
  reduceMotion: false,
}
export const restrictions = ['blockCanvas', 'noGL', 'strictGL', 'blockDevices', 'blockXR', 'reduceMotion']
export const colorProfiles = [
  ['', '跟随系统'],
  ['srgb', 'sRGB · 24 位 · SDR'],
  ['p3', 'Display P3 · 24 位 · SDR'],
  ['hdr10', 'P3 · 30 位 · HDR10'],
]
export function graphicsDefaults(engine, db) {
  return { gpuModel: '', warp: engine === db.fpKey, colorProfile: engine === db.fpKey ? 'srgb' : '' }
}
function checkGraphics(p, db) {
  if (
    p.gpuModel &&
    (p.engine !== db.fpKey ||
      p.warp ||
      p.noGPU ||
      p.noGL ||
      p.strictGL ||
      !db.gpuModels?.some((m) => m.name === p.gpuModel))
  )
    throw Error('所选型号需要匹配的本机显卡和 Chromix 硬件加速。请检查图形设置。')
  if (typeof p.warp !== 'boolean' || !colorProfiles.some(([key]) => key === p.colorProfile))
    throw Error('图形设置无效，请重新选择 WebGL 和色彩模式。')
  if (p.engine === db.legacyKey && (p.warp || p.colorProfile)) throw Error('旧版 FPC 不支持新版图形设置。')
  if (p.warp && (p.noGPU || p.noGL || p.strictGL)) throw Error('WARP 与禁用 GPU 或 WebGL 冲突。')
}
export const tags = (p) => (p.tags || '').split(/[,，\s]+/).filter(Boolean)
export function engineAdvice(choice, choices, stable = '') {
  if (!choice?.pinned) return ''
  const compare = (a, b) => {
    const v = a.split('.').map(Number),
      w = b.split('.').map(Number)
    for (let i = 0; i < 4; i++) if (v[i] !== w[i]) return v[i] - w[i]
    return 0
  }
  const local = choices
    .filter((c) => c.key === 'Chrome' || c.key.startsWith('CFT '))
    .sort((a, b) => compare(a.version, b.version))
    .at(-1)
  const reference = stable || local?.version
  const source = stable
    ? 'Google 稳定版'
    : local?.key === 'Chrome'
      ? '本机 Chrome'
      : '本机 Chrome for Testing'
  if (reference && choice.key.startsWith('CFT ') && compare(choice.version, reference) < 0)
    return '低于' + source + ' ' + reference + '，请检查独立版更新。'
  if (reference && Number(choice.version.split('.')[0]) < Number(reference.split('.')[0]))
    return '主版本低于' + source + ' ' + reference.split('.')[0] + '，请向该内核发布方核对安全更新。'
  return '固定版本不会自动更新，请定期核对安全补丁。'
}
export const locationModes = [
  ['', '浏览器默认'],
  ['ip', '基于 IP'],
  ['custom', '自定义'],
  ['block', '禁止'],
]
export const positionFields = [
  ['latitude', '纬度', -90, 90],
  ['longitude', '经度', -180, 180],
  ['accuracy', '精度（米）', 0.01, 10000000],
]
export function positionError(value, label, min, max) {
  if (
    typeof value !== 'string' ||
    value.length > 32 ||
    !/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)$/.test(value) ||
    +value < min ||
    +value > max
  )
    return label + '应在 ' + min + ' 至 ' + max + ' 之间。'
  return ''
}
function checkLocation(p) {
  if (!locationModes.some(([value]) => value === (p.geo ?? ''))) throw Error('位置模式无效。')
  if (
    'geoAllow' in p &&
    (typeof p.geoAllow !== 'boolean' || (p.geoAllow && !['custom', 'ip'].includes(p.geo)))
  )
    throw Error('位置权限无效。')
  for (const [key, ...limits] of positionFields) {
    if (p.geo === 'custom') {
      const problem = positionError(p[key], ...limits)
      if (problem) throw Error(problem)
    } else if (key in p) throw Error('仅自定义位置可包含坐标及精度。')
  }
}
const common = [
  'name',
  'group',
  'tags',
  'note',
  'engine',
  'urls',
  'proxy',
  'network',
  'platform',
  'alias',
  ...Object.keys(daily),
]
const fp = ['cpu', 'timezone', 'nativeAudio']
export function configFields(p, db) {
  const keys =
    p.engine === db.fpKey
      ? common.concat(fp, 'screen', 'ram', 'varyCanvas', 'varyFonts')
      : p.engine === db.legacyKey
        ? common.concat(fp, 'nativeGpu', 'nativeRects')
        : common
  const fields = Object.fromEntries(keys.map((k) => [k, p[k]]))
  for (const key of ['blockCamera','blockMic','blockLan']) if (p[key]) fields[key] = true
  if (p.requireProxy) fields.requireProxy = true
  if (p.geo) fields.geo = p.geo
  if (p.geo === 'ip' || p.geo === 'custom') fields.geoAllow = !!p.geoAllow
  if (p.geo === 'custom') for (const [key] of positionFields) fields[key] = p[key]
  checkLocation(fields)
  if (p.ipLang) fields.ipLang = true
  if (p.ipZone && (p.engine === db.fpKey || p.engine === db.legacyKey)) fields.ipZone = true
  if (p.warp || p.colorProfile || p.gpuModel)
    Object.assign(fields, { warp: p.warp, colorProfile: p.colorProfile })
  if (p.gpuModel) fields.gpuModel = p.gpuModel
  return fields
}
export function exportConfig(selected, db) {
  const items = selected.map((p) => configFields(p, db))
  if (items.some((x) => x.blockCamera || x.blockMic || x.blockLan)) return { format: 'islet-10', items }
  if (items.some((x) => x.requireProxy)) return { format: 'islet-9', items }
  if (items.some((x) => x.geo)) return { format: 'islet-8', items }
  const format = items.some((x) => x.ipLang || x.ipZone)
    ? 'islet-7'
    : items.some((x) => x.gpuModel)
      ? 'islet-6'
      : items.some((x) => x.warp || x.colorProfile)
        ? 'islet-5'
        : items.some((x) => x.engine === db.fpKey)
          ? 'islet-4'
          : items.some((x) => x.engine === db.legacyKey)
            ? 'islet-3'
            : items.some((x) => x.network === 'system')
              ? 'islet-2'
              : 'islet-1'
  return { format, items }
}
export function readConfig({ format, items }, db) {
  const version = typeof format === 'string' && /^islet-(?:[1-9]|10)$/.test(format) ? Number(format.slice(6)) : 0
  if (!version || !Array.isArray(items) || !items.length || items.length > 200)
    throw Error('请选择 Proxy Browser 导出的配置文件，每次最多导入 200 条。')
  if (
    items.some(
      (p) =>
        !p ||
        typeof p !== 'object' ||
        Array.isArray(p) ||
        Object.values(p).some((v) => !['string', 'boolean'].includes(typeof v)),
    )
  )
    throw Error('配置内容无效。')
  if (format !== 'islet-1' && items.some((x) => !['direct', 'system'].includes(x.network)))
    throw Error('配置缺少有效的连接方式。')
  if (items.some((x) => x.proxy && !db.nodes.some((n) => n.id === x.proxy)))
    throw Error('本机缺少原代理，已停止导入以免误用直连。')
  for (const p of items) {
    for (const key of ['blockCamera','blockMic','blockLan'])
      if (key in p && (version < 10 || typeof p[key] !== 'boolean')) throw Error('设备与网络权限需要 islet-10 格式。')
    if ('requireProxy' in p && (version < 9 || typeof p.requireProxy !== 'boolean'))
      throw Error('代理锁定设置需要有效的 islet-9 配置。')
    if (p.requireProxy && (!p.proxy || !p.restrictRtc)) throw Error('仅限绑定代理的环境缺少节点或 UDP 限制。')
    if (['geo', 'geoAllow', 'latitude', 'longitude', 'accuracy'].some((k) => k in p) && version < 8)
      throw Error('位置设置需要 islet-8 格式。')
    checkLocation(p)
    for (const key of ['ipLang', 'ipZone']) {
      if (key in p && (version < 7 || typeof p[key] !== 'boolean'))
        throw Error('跟随 IP 需要有效的 islet-7 配置。')
    }
    if (p.ipZone && p.engine !== db.fpKey && p.engine !== db.legacyKey)
      throw Error('当前内核仅支持系统时区。')
    if ('gpuModel' in p && (version < 6 || !p.gpuModel || typeof p.gpuModel !== 'string'))
      throw Error('自定义显卡型号需要 islet-6 或更新格式。')
    if ('warp' in p || 'colorProfile' in p || 'gpuModel' in p) {
      if (version < 5) throw Error('新版图形设置需要 islet-5 或更新格式。')
      checkGraphics(p, db)
    }
  }
  if (
    items.some((x) => x.engine === db.fpKey) &&
    (version < 4 || !db.choices.some((c) => c.key === db.fpKey))
  )
    throw Error('Chromix 配置需要 islet-4 或更新格式，请先在新建环境中下载对应内核。')
  if (
    items.some((x) => x.engine === db.legacyKey) &&
    (version < 3 || !db.choices.some((c) => c.key === db.legacyKey))
  )
    throw Error('旧版指纹配置需要 FPC 内核及 islet-3 或以上格式。')
  return items
}
export function pages(raw = '') {
  const urls = []
  for (const [i, line] of raw.split('\n').entries()) {
    let v = line.trim()
    if (!v) continue
    if (!/^[a-z][a-z\d+.-]*:/i.test(v) || /^[\w.-]+:\d+(\/|$)/.test(v)) v = 'https://' + v
    try {
      const u = new URL(v)
      if (!/^https?:$/.test(u.protocol) || u.username || u.password || /["\\\x00-\x1f]/.test(v)) throw Error()
      if (!urls.includes(u.href)) urls.push(u.href)
    } catch {
      return { error: '第 ' + (i + 1) + ' 行需要有效的 HTTP 或 HTTPS 网址，不能包含账号密码。' }
    }
  }
  return urls.length > 12 ? { error: '最多填写 12 个不同网址。' } : { urls }
}
export function engineChoices(db, mode, current) {
  const rank = ({ key }) => {
    if (key === db.fpKey) return 0
    if (key === 'Chrome') return 1
    if (key === 'Edge') return 2
    if (key.startsWith('CFT ')) return 3
    return 4
  }
  // Keep the server's newest-first order within Chrome for Testing.
  return db.choices
    .filter((c) => mode === 'edit' ? c.key === current : c.key !== db.legacyKey || current === db.legacyKey)
    .sort((a, b) => rank(a) - rank(b))
}
export function initialForm(db, source, mode, group) {
  const base = {
    ...daily,
    name: '',
    group: group === '*' ? '' : group,
    tags: '',
    note: '',
    urls: '',
    platform: '',
    alias: '',
    engine: source?.engine ?? engineChoices(db, mode)[0]?.key ?? '',
    network: 'system',
    requireProxy: false,
    blockCamera: false, blockMic: false, blockLan: false,
    cpu: '',
    timezone: '',
    ipZone: mode === 'new' || mode === 'many',
    ipLang: mode === 'new' || mode === 'many',
    geo: mode === 'new' || mode === 'many' ? 'block' : '',
    geoAllow: false,
    screen: '',
    ram: '',
    nativeAudio: false,
    nativeGpu: false,
    nativeRects: false,
    varyFonts: true,
    varyCanvas: true,
  }
  const p = {
    ...base,
    ...graphicsDefaults(mode === 'new' || mode === 'many' ? base.engine : null, db),
    ...source,
  }
  if (source?.engine !== db.fpKey) {
    p.varyFonts = true
    p.varyCanvas = true
  }
  return {
    ...p,
    latitude: p.latitude || '0',
    longitude: p.longitude || '0',
    accuracy: p.accuracy || '1000',
    id: mode === 'edit' ? source.id : '',
    name: mode === 'copy' ? source.name.slice(0, 96) + ' 副本' : p.name,
    proxy: p.proxy || (p.network === 'system' ? 'system' : ''),
    names: '',
    link: '',
    nodeName: '',
    rotate: false,
    template: '',
  }
}
export function prepare(form, mode, db) {
  checkGraphics(form, db)
  const inline = form.proxy === 'inline',
    system = form.proxy === 'system'
  const parsed = pages(form.urls)
  if (form.requireProxy && (!form.proxy || system)) throw Error('请绑定代理，或关闭「仅限绑定代理」。')
  if (parsed.error) throw Error(parsed.error)
  if (inline && !form.link.trim()) throw Error('请先填写代理链接。')
  const data = { rotate: !!form.rotate }
  if (inline) Object.assign(data, { link: form.link.trim(), nodeName: form.nodeName })
  const profile = {
    ...configFields(form, db),
    id: form.id,
    network: system ? 'system' : 'direct',
    proxy: system || inline ? '' : form.proxy,
    urls: parsed.urls.join('\n'),
    restrictRtc: !!(form.restrictRtc || (!system && form.proxy)),
    noGL: form.noGL || form.strictGL,
  }
  if (mode !== 'many') return ['save', { ...data, profile }]
  const names = form.names
    .split('\n')
    .map((s) => s.trim())
    .filter(Boolean)
  if (!names.length || names.length > 200) throw Error('每行填写一个环境名称，最多 200 个。')
  return ['add', { ...data, items: names.map((name) => ({ ...profile, name })) }]
}
export function summary(form, db, draft) {
  if (draft) form = { ...form, seed: draft.seed }
  const stable = draft || (form.id && form.seed && !form.rotate)
  const threads = +form.cpu || (stable ? db.threads[form.seed % db.threads.length] : null)
  const offset = Math.floor(form.seed / db.threads.length)
  const screen = form.screen || (stable ? db.screens[offset % db.screens.length] : '')
  const tier = threads <= 6 ? 0 : threads <= 12 ? 1 : 2
  const ram = form.ram || (stable ? db.memorySizes[tier + (Math.floor(offset / db.screens.length) % 2)] : '')
  return {
    threads: threads || '随机固定',
    screen: screen.replace('x', ' × ') || '随机固定',
    ram: ram ? ram + ' GiB' : '随处理器分配',
  }
}

export function review(f, db) {
  const problems = []
  const add = (tab, text, block = true) => problems.push({ tab, text, block })
  if (f.requireProxy && (!f.proxy || f.proxy === 'system')) add(1, '仅限绑定代理需要指定节点。')
  if (f.proxy === 'inline' && !f.link.trim()) add(1, '请填写新代理链接。')
  const url = pages(f.urls)
  if (url.error) add(2, url.error)
  if (f.geo === 'custom') {
    for (const [key, ...limits] of positionFields) {
      const issue = positionError(f[key], ...limits)
      if (issue) add(3, issue)
    }
  }
  try { checkGraphics(f, db) } catch (e) { add(3, e.message) }
  if ((f.warp || f.gpuModel) && (f.noGPU || f.strictGL || f.noGL) && !problems.some(x => x.tab === 3))
    add(3, '指定渲染模式与 3D 限制冲突。')
  if (f.engine === db.fpKey && f.varyCanvas && f.blockCanvas)
    add(4, 'Canvas 读取已禁止，像素扰动不会生效。', false)
  if (f.maximize && f.size) add(4, '最大化优先，指定窗口尺寸将被忽略。', false)
  return problems
}

export function previewRows(form, db, draft) {
  const device = summary(form, db, draft)
  const modern = form.engine === db.fpKey
  return [
    ['逻辑处理器', String(device.threads)],
    ...(modern ? [['屏幕',device.screen],['内存',device.ram]] : []),
    ['设备名称', draft?.deviceName || '未分配'],
    ['MAC 地址', draft?.mac || '未分配'],
    ['指纹编号', draft?.seed ? String(draft.seed) : '待生成'],
  ]
}
