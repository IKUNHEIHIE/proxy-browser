// Keep a single opt-in snapshot in the diagnostic page's own browser profile.
// Only compare the observations below, never user settings, URLs or locations.
const tracked = new Set(['WebGL 1 渲染器', 'WebGL 2 渲染器', 'WebGPU 厂商与架构',
  'WebGPU 设备创建', '文本宽度摘要', 'Canvas 像素摘要', '离线音频摘要',
  '屏幕分辨率 (CSS px)', '色域 (color-gamut)', '动态范围 (dynamic-range)',
  '逻辑处理器', '设备内存 (GiB)', '语言', '时区'])

export const baselineKey = 'proxy-browser.inspect.baseline.v1'

export function observations(rows) {
  const values = {}
  for (const { title, left, right } of rows) {
    if (!tracked.has(title)) continue
    values[title] = String(left ?? '—')
    if (right != null) values[title + ' · Worker'] = String(right)
  }
  return values
}

export function parseBaseline(raw) {
  if (raw === null) return null
  const value = JSON.parse(raw)
  if (!value || !Number.isFinite(value.time) || !/^[A-F0-9]{8}$/.test(value.code) ||
      !value.values || !Object.keys(value.values).length || Object.entries(value.values).some(
        ([key, v]) => !tracked.has(key.replace(/ · Worker$/, '')) || typeof v !== 'string' || v.length > 1024))
    throw Error('无效的诊断数据')
  return value
}

export function changes(previous, current) {
  return [...new Set([...Object.keys(previous), ...Object.keys(current)])]
    .filter((key) => previous[key] !== current[key])
    .map((key) => [key, previous[key] ?? '未取得', current[key] ?? '未取得'])
}
