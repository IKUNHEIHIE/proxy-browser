export const daily = {
  lang: '',
  size: '',
  zoom: '',
  maximize: false,
  start: 'default',
  restoreTabs: true,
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
export const controls = {
  portGuard: false, portAllow: '', noWebGPU: false, preferGPU: false, launchOptions: '', dnt: '',
}
export const launchLabels = {
  '--disable-notifications': '关闭通知', '--disable-extensions': '停用扩展',
  '--disable-print-preview': '关闭打印预览', '--disable-smooth-scrolling': '关闭平滑滚动',
  '--disable-pinch': '关闭捏合缩放', '--disable-translate': '关闭翻译提示',
  '--blink-settings=imagesEnabled=false': '不加载图片', '--autoplay-policy=user-gesture-required': '需交互才能自动播放',
}
export const switchList = s => (s || '').split('\n').map(v=>v.trim()).filter(Boolean)
export function checkControls(p,db) {
  for(const key of Object.keys(controls))
    if(key in p && typeof p[key] !== typeof controls[key])throw Error('隐私或启动选项格式无效。')
  if(!['','on','off'].includes(p.dnt ?? ''))throw Error('请重新选择 Do Not Track。')
  if(p.preferGPU && (p.noGPU || p.strictGL || p.warp))throw Error('硬件加速选项冲突。')
  if((p.cpu==='native'||p.ram==='native') && p.engine!==db.fpKey)throw Error('独立切换本机读数需要 Chromix。')
  if(p.portAllow){
    const ports=p.portAllow.split(/[,，]/).map(x=>x.trim())
    if(!p.portGuard || p.portAllow.length>192 || ports.length>32 || new Set(ports).size!==ports.length ||
      ports.some(x=>!/^[1-9]\d{0,4}$/.test(x) || Number(x)>65535))
      throw Error('本地端口例外最多 32 个，使用逗号分隔不重复的端口号（1–65535）。')
  }
  const args=switchList(p.launchOptions)
  if(p.launchOptions?.length>1024 || new Set(args).size!==args.length ||
      args.some(x=>!Object.hasOwn(launchLabels,x) || !db.launchSwitches?.includes(x)))
    throw Error('启动参数未获支持或有重复，请从列表选择。')
}
function checkRecords(p) {
  if(p.localName && !/^[a-z0-9][a-z0-9-]{0,30}$/i.test(p.localName))
    throw Error('本地设备名称限 1–31 位字母、数字或连字符，不能以连字符开头。')
  if(p.localMac && !/^[a-f0-9]{2}(-[a-f0-9]{2}){5}$/i.test(p.localMac))
    throw Error('请使用 02-12-34-56-78-9A 格式的本地 MAC 地址。')
}
export const rtcModes = {
  tcp: '代理优先（TCP）', relay: '仅 TURN 中继', udp: '代理 UDP · 指定 TURN（实验）', off: '禁用网页连接', native: '浏览器默认',
}
export const canvasModes = {
  native: '原生绘图', frames: '平衡 · 限制跨源嵌入页', noise: '像素扰动', block: '严格 · 禁止读取',
}
export const rtcMode = (p, bound) => p.rtcPolicy || (bound || p.restrictRtc ? 'tcp' : 'native')
export const canvasMode = (p, modern) => p.blockCanvas ? 'block' : p.canvasFrames ? 'frames'
  : modern && p.varyCanvas ? 'noise' : 'native'
function checkPrivacy(p, db) {
  if ('canvasAllow' in p && (typeof p.canvasAllow !== 'string' || p.canvasAllow.length>2048 || (p.canvasAllow && !p.canvasFrames)))
    throw Error('画布例外仅用于平衡模式，最多 2048 个字符。')
  const hosts = new Set((p.canvasAllow || '').toLowerCase().split('\n').map(x => x.trim()).filter(Boolean))
  if (hosts.size > 20 || [...hosts].some(x=> x.length>253 || !/^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$/.test(x)))
    throw Error('画布例外最多 20 个完整域名，每行一个，不含协议、端口或路径。')
  for (const key of ['blockCanvas','varyCanvas','canvasFrames','restrictRtc','probeUdp'])
    if (key in p && typeof p[key] !== 'boolean') throw Error('无效的隐私设置。')
  if ('rtcPolicy' in p && !['', 'off', 'relay', 'udp'].includes(p.rtcPolicy)) throw Error('未知的 WebRTC 策略。')
  if ('turnIp' in p && typeof p.turnIp !== 'string') throw Error('TURN 地址无效。')
  if (p.rtcPolicy === 'udp') {
    if (db.nodes.some(n => n.id === p.proxy && n.kind === 'HTTP') ||
        (p.proxy === 'inline' && /^http:/i.test((p.link || '').trim()))) throw Error('HTTP 节点不支持 TURN / UDP，请更换节点。')
    if (!p.proxy || p.proxy === 'system' || typeof p.turnIp !== 'string' || !/^(?:\d{1,3}\.){3}\d{1,3}$/.test(p.turnIp)
      || p.turnIp.split('.').some(s => +s>255 || String(+s)!==s)) throw Error('代理 UDP 需要绑定节点并填写 TURN 服务的公网 IPv4。')
    const [a,b,c] = p.turnIp.split('.').map(Number)
    if ([0,10,127].includes(a) || a>=224 || (a===100 && b>=64 && b<=127) ||
        (a===169 && b===254) || (a===172 && b>=16 && b<=31) || (a===192 && (b===168 ||
          (b===0 && [0,2].includes(c)) || (b===88 && c===99))) ||
        (a===198 && (b===18 || b===19 || (b===51 && c===100))) || (a===203 && b===0 && c===113))
      throw Error('TURN 服务器需使用公网 IPv4。')
  } else if (p.turnIp) throw Error('仅代理 UDP 模式支持指定 TURN。')
  if (p.rtcPolicy && !p.restrictRtc) throw Error('此模式需要限制非代理 UDP。')
  if (p.probeUdp && (!p.proxy || p.proxy === 'system' || !p.restrictRtc || p.rtcPolicy === 'off'))
    throw Error('UDP 探测需要绑定代理并允许 WebRTC。')
  if (p.canvasFrames && (p.blockCanvas || p.varyCanvas)) throw Error('Canvas 模式冲突。')
}
export const colorProfiles = [
  ['', '跟随系统'],
  ['srgb', 'sRGB · 24 位 · SDR'],
  ['p3', 'Display P3 · 24 位 · SDR'],
  ['hdr10', 'P3 · 30 位 · HDR10'],
]
export function graphicsDefaults(engine, db) {
  return { gpuModel: '', warp: false, colorProfile: engine === db.fpKey ? 'srgb' : '' }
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
  for(const key of Object.keys(controls)) if(p[key]) fields[key]=p[key]
  for (const key of ['rtcPolicy','canvasFrames','probeUdp','turnIp','canvasAllow']) if (p[key]) fields[key] = p[key]
  for (const key of ['blockCamera','blockMic','blockLan']) if (p[key]) fields[key] = true
  if (p.skipNetwork) fields.skipNetwork = true
  if (p.verifyRoute && p.proxy && p.proxy!=='system') fields.verifyRoute = true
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
  if(items.some(p=>p.skipNetwork||p.verifyRoute)) return {format:'islet-13',items}
  if(items.some(p => p.cpu==='native'||p.ram==='native'||Object.keys(controls).some(k=>p[k])))
    return {format:'islet-12',items}
  if (items.some(p => p.rtcPolicy || p.canvasFrames || p.probeUdp)) return { format: 'islet-11', items }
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
  const version = typeof format === 'string' && /^islet-(?:[1-9]|10|11|12|13)$/.test(format) ? Number(format.slice(6)) : 0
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
    if ('verifyRoute' in p && (version<13 || typeof p.verifyRoute !== 'boolean' || (p.verifyRoute&&!p.proxy))) throw Error('节点预检需要已绑定代理的 islet-13 配置。')
    if ('skipNetwork' in p && (version<13 || typeof p.skipNetwork !== 'boolean')) throw Error('启动检测偏好需要 islet-13 格式。')
    if ('localMac' in p || 'localName' in p) throw Error('不允许导入本地设备记录。')
    if(version<12 && (p.cpu==='native'||p.ram==='native'||Object.keys(controls).some(k=>k in p)))
      throw Error('新版环境选项需要 islet-12 格式。')
    checkControls(p,db)
    if (version < 11 && ['rtcPolicy','canvasFrames','probeUdp','turnIp','canvasAllow'].some(k => k in p))
      throw Error('新版隐私设置需要 islet-11 格式。')
    checkPrivacy(p,db)
    if ('restoreTabs' in p && typeof p.restoreTabs !== 'boolean') throw Error('恢复标签页设置无效。')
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
    ...controls, localName:'', localMac:'', skipNetwork:false,verifyRoute:false,
    portGuard: mode === 'new' || mode === 'many',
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
    geo: mode === 'new' || mode === 'many' ? 'ip' : '',
    geoAllow: false,
    screen: '',
    ram: '',
    nativeAudio: false,
    nativeGpu: false,
    nativeRects: false,
    varyFonts: false,
    varyCanvas: false,
    rtcPolicy: '', canvasFrames: mode === 'new' || mode === 'many', probeUdp: false, turnIp: '', canvasAllow: '',
  }
  const p = {
    ...base,
    ...graphicsDefaults(mode === 'new' || mode === 'many' ? base.engine : null, db),
    ...source,
  }
  if (![db.fpKey,db.legacyKey].includes(p.engine)) p.ipZone = false
  if (source?.engine !== db.fpKey) {
    p.varyFonts = false
    p.varyCanvas = false
  }
  if(mode!=='edit'){p.localName='';p.localMac=''}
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
  checkControls(form,db)
  checkRecords(form)
  checkGraphics(form, db)
  checkPrivacy(form,db)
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
  if(mode!=='many' && [db.fpKey,db.legacyKey].includes(form.engine)){
    if(form.localName)profile.localName=form.localName
    if(form.localMac)profile.localMac=form.localMac.toUpperCase()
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
  const threads = form.cpu==='native' ? db.localThreads : +form.cpu || (stable ? db.threads[form.seed % db.threads.length] : null)
  const offset = Math.floor(form.seed / db.threads.length)
  const screen = form.screen || (stable ? db.screens[offset % db.screens.length] : '')
  const tier = threads <= 6 ? 0 : threads <= 12 ? 1 : 2
  const ram = form.ram || (stable ? db.memorySizes[tier + (Math.floor(offset / db.screens.length) % 2)] : '')
  return {
    threads: form.cpu==='native' ? '本机读数' : threads || '随机固定',
    screen: screen.replace('x', ' × ') || '随机固定',
    ram: ram==='native' ? '本机读数' : ram ? ram + ' GiB' : '随处理器分配',
  }
}

export function review(f, db) {
  const problems = []
  const add = (tab, text, block = true) => problems.push({ tab, text, block })
  try { checkControls(f,db) } catch(e) { add(e.message.startsWith('启动参数')?4:e.message.includes('端口')?1:3,e.message) }
  try { checkRecords(f) } catch(e) { add(3,e.message) }
  try { checkPrivacy(f, db) } catch (e) { add(/TURN|UDP|WebRTC/.test(e.message)?1:3,e.message) }
  if (f.requireProxy && (!f.proxy || f.proxy === 'system')) add(1, '仅限绑定代理需要指定节点。')
  if (f.proxy === 'inline' && !f.link.trim()) add(1, '请填写新代理链接。')
  const url = pages(f.urls)
  if (url.error) add(2, url.error)
  if (f.geo === 'custom') {
    for (const [key, ...limits] of positionFields) {
      const issue = positionError(f[key], ...limits)
      if (issue) add(1, issue)
    }
  }
  try { checkGraphics(f, db) } catch (e) { add(3, e.message) }
  if ((f.warp || f.gpuModel) && (f.noGPU || f.strictGL || f.noGL) && !problems.some(x => x.tab === 3))
    add(3, '指定渲染模式与 3D 限制冲突。')
  if (f.engine === db.fpKey && f.varyCanvas && f.blockCanvas)
    add(3, 'Canvas 读取已禁止，像素扰动不会生效。', false)
  if (f.maximize && f.size) add(3, '最大化优先，指定窗口尺寸将被忽略。', false)
  return problems
}

export function previewRows(form, db, draft) {
  const device = summary(form, db, draft)
  const modern = form.engine === db.fpKey
  return [
    ['逻辑处理器', String(device.threads)],
    ...(modern ? [['屏幕',device.screen],['内存',device.ram]] : []),
    ['设备名称', form.localName || (draft?.localName ? '保存后重新分配' : draft?.deviceName) || '未分配'],
    ['MAC 地址', form.localMac?.toUpperCase() || (draft?.localMac ? '保存后重新分配' : draft?.mac) || '未分配'],
    ['指纹编号', draft?.seed ? String(draft.seed) : '待生成'],
  ]
}
