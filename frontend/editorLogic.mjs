import { daily, controls, graphicsDefaults, prepare } from './model.mjs'

export const presetNames = { daily: '日常浏览', private: '增强隐私', dev: '开发调试' }

export function preset(engine, db, key = 'daily') {
  const base = {
    ...daily,
    ...controls,
    ...graphicsDefaults(engine, db),
    portGuard: true,
    ipLang: true,
    ipZone: [db.fpKey, db.legacyKey].includes(engine),
    timezone: '',
    geo: 'ip',
    geoAllow: false,
    cpu: '',
    screen: '',
    ram: '',
    blockLan: false,
    blockCamera: false,
    blockMic: false,
    skipNetwork: false,
    varyCanvas: false,
    varyFonts: false,
    nativeAudio: false,
    nativeRects: false,
    nativeGpu: false,
    rtcPolicy: '',
    canvasFrames: true,
    canvasAllow: '',
    turnIp: '',
    probeUdp: false,
  }
  if (key === 'private')
    return {
      ...base,
      geo: 'block',
      noWebGPU: true,
      rtcPolicy: 'off',
      canvasFrames: false,
      blockCanvas: true,
      blockCamera: true,
      blockMic: true,
      blockLan: true,
      skipNetwork: true,
      ipLang: false,
      ipZone: false,
    }
  if (key === 'dev')
    return {
      ...base,
      geo: '',
      portGuard: false,
      canvasFrames: false,
      skipNetwork: true,
      ipLang: false,
      ipZone: false,
    }
  return base
}

// Names, accounts, routes, URL lists, exact coordinates and local identifiers never enter a preset.
export function preferences(form, db) {
  const values = Object.fromEntries(Object.keys(preset(form.engine, db)).map((key) => [key, form[key]]))
  for (const key of ['portAllow', 'canvasAllow', 'geoAllow', 'turnIp', 'probeUdp']) delete values[key]
  if (values.geo === 'custom') values.geo = 'block'
  if (values.rtcPolicy === 'udp') values.rtcPolicy = 'off'
  return { ...values, engine: form.engine }
}
export function batchRows(form) {
  const counts = new Map()
  return form.names
    .split('\n')
    .map((n) => n.trim())
    .filter(Boolean)
    .map((name) => {
      const i = counts.get(name) || 0
      counts.set(name, i + 1)
      return { name, key: JSON.stringify([name, i]), repeated: i > 0 }
    })
}
export function numberedNames(prefix, count) {
  if (!Number.isInteger(+count) || +count < 1 || +count > 200) throw Error('请输入 1 至 200 之间的整数。')
  return Array.from(
    { length: +count },
    (_, i) => (prefix.trim() || '环境') + '-' + String(i + 1).padStart(3, '0'),
  ).join('\n')
}
export function batchPlan(form, db, assignments) {
  const rows = batchRows(form)
  if (!rows.length || rows.length > 200) throw Error('每行填写一个环境名称，最多 200 个。')
  const used = new Set(db.profiles.filter((p) => !p.trash).map((p) => p.name))
  const items = rows.map(({ name, key }, index) => {
    const proxy = assignments[key] ?? form.proxy
    if (!name || name.length > 100 || used.has(name))
      throw Error('第 ' + (index + 1) + ' 行名称重复或过长，请修改。')
    used.add(name)
    if (proxy !== 'system' && proxy !== '' && proxy !== 'inline' && !db.nodes.some((n) => n.id === proxy))
      throw Error('第 ' + (index + 1) + ' 行代理不可用，请重新选择。')
    if (form.proxy === 'inline' && proxy !== 'inline') throw Error('请先保存新增代理再逐行分配。')
    const requireProxy = form.requireProxy || (key in assignments && !!proxy && proxy !== 'system')
    const verifyRoute = key in assignments ? !!proxy && proxy !== 'system' : form.verifyRoute
    return prepare({ ...form, name, proxy, requireProxy, verifyRoute }, 'new', db)[1].profile
  })
  return { items, ...(form.proxy === 'inline' ? { link: form.link.trim(), nodeName: form.nodeName } : {}) }
}
export function conflicts(db, result, current) {
  if (!result) return []
  const values = new Set([result.ip, result.ipv6].filter(Boolean))
  return db.profiles
    .filter((p) => p.id !== current && !p.trash)
    .filter((p) => {
      const record = db.exits?.[p.id]
      return record && (values.has(record.v4) || values.has(record.v6))
    })
    .map((p) => p.name)
}

export function routeHistory(db, rows, assignments, fallback) {
  const byNode = new Map(),
    byAddress = new Map()
  for (const p of db.profiles) {
    if (p.trash || !p.proxy) continue
    const saved = db.exits?.[p.id]
    for (const ip of [saved?.v4, saved?.v6].filter(Boolean)) {
      if (!byNode.has(p.proxy)) byNode.set(p.proxy, new Set())
      byNode.get(p.proxy).add(ip)
      byAddress.set(ip, (byAddress.get(ip) || 0) + 1)
    }
  }
  const counts = new Map()
  for (const row of rows) {
    const proxy = assignments[row.key] ?? fallback
    counts.set(proxy, (counts.get(proxy) || 0) + 1)
  }
  return (proxy) => {
    if (!proxy || proxy === 'system') return ''
    if (counts.get(proxy) > 1) return '共用节点'
    if ([...(byNode.get(proxy) || [])].some((ip) => byAddress.get(ip) > 1)) return '历史出口重复'
    return ''
  }
}
