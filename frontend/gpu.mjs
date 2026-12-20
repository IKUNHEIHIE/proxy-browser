// The report embeds these pure functions in both the main page and its offline worker.
export async function readAdapter() {
  if (!navigator.gpu) return { state: '无 WebGPU 接口' }
  let timer
  try {
    const probe = async () => {
      const adapter = await navigator.gpu.requestAdapter()
      if (!adapter) return { state: '无适配器' }
      const info = adapter.info
      if (!info) return { state: '缺少适配器信息' }
      const result = {
        state: '可用',
        vendor: info.vendor,
        architecture: info.architecture,
        device: info.device || '',
        description: info.description || '',
        fallback: info.isFallbackAdapter,
      }
      try {
        const device = await adapter.requestDevice()
        result.ready = !!device
        device?.destroy()
      } catch {
        result.ready = false
      }
      return result
    }
    return await Promise.race([
      probe(),
      new Promise((resolve) => {
        timer = setTimeout(() => resolve({ state: '检测超时' }), 3000)
      }),
    ])
  } catch {
    return { state: '查询失败' }
  } finally {
    clearTimeout(timer)
  }
}

export function adapterProblem(info, model) {
  if (!model) return '当前电脑不支持所选显卡系列'
  if (!info || info.state !== '可用') return info?.state || '缺少 WebGPU 数据'
  if (info.fallback !== false || !info.ready) return '未确认 WebGPU 硬件设备'
  if (info.vendor !== 'nvidia' || info.architecture !== model.architecture) return '厂商或架构不同'
  // A raw PCI identifier cannot be inferred from a marketing name.
  if (info.device) return 'WebGPU 公开了设备编号，不能确认型号一致'
  if (info.description && info.description !== model.name) return 'WebGPU 的设备描述与所选型号不同'
  return ''
}

// A renderer string is a browser observation. WebGPU can use a different device.
export function renderPath(result) {
  if (!result) return '未检测'
  const names = [result.renderer, result.renderer2].filter(Boolean)
  if (!names.length)
    return result.webgl === '不可用' && result.webgl2 === '不可用' ? 'WebGL 不可用' : '无法确认'
  const software = names.filter((name) =>
    /Microsoft Basic Render (Driver|Adapter)|\bWARP\b|SwiftShader|llvmpipe|softpipe|software rasterizer/i.test(name))
  if (software.length) return software.length === names.length ? '软件渲染' : '渲染路径不同'
  if (names.length < 2 || names[0] !== names[1]) return '无法确认'
  if (/NVIDIA|Radeon|Intel|GeForce|Adreno|Apple GPU|Mali-/i.test(names[0])) return '硬件渲染迹象'
  return '无法确认'
}

export function graphicsStatus(result, model) {
  if (!result) return '未检测'
  const info = result.adapter
  const renderer = result.renderer || ''
  if (model) {
    const problem = adapterProblem(info, model)
    if (problem) return problem
    const target = 'ANGLE (NVIDIA, ' + model.name + ' Direct3D11 vs_5_0 ps_5_0, D3D11)'
    if (renderer !== target || result.renderer2 !== target) return 'WebGL 型号不同'
    if (result.webglVendor !== 'Google Inc. (NVIDIA)' || result.webgl2Vendor !== result.webglVendor)
      return 'WebGL 厂商不同'
    return '型号与架构相容'
  }
  if (!renderer || !result.renderer2 || info?.state !== '可用') return '无法比较'
  if (!info.ready) return 'WebGPU 设备创建失败'
  if (info.fallback !== false) return '未确认硬件适配器'
  if (renderer !== result.renderer2) return 'WebGL 两版本不同'
  if (!info.vendor) return '缺少厂商'
  if (!renderer.toLowerCase().includes(info.vendor.toLowerCase())) return '厂商不同'
  return '厂商相同'
}

// Separate observed capabilities from checks against explicitly configured values.
export function compatibility(main, worker, bounds, warp, webgpuOff=false) {
  const issues = []
  const differences = []
  if (!worker) issues.push('Worker 未完成检测，无法核对两端读数。')
  else {
    for (const [key, label] of Object.entries({
      cpu: '逻辑处理器',
      memory: '内存',
      lang: '语言',
      languages: '语言列表',
      locale: '日期格式',
      zone: '时区',
      fonts: '文字测量',
      pixels: 'Canvas',
      renderer: 'WebGL 1',
      renderer2: 'WebGL 2',
      webglVendor: 'WebGL 1 厂商',
      webgl2Vendor: 'WebGL 2 厂商',
      webgl: 'WebGL 1 可用性',
      webgl2: 'WebGL 2 可用性',
      gpu: 'WebGPU 接口',
    }))
      if (main[key] !== worker[key]) differences.push(label)
    if (
      ['state', 'ready', 'vendor', 'architecture', 'device', 'description', 'fallback'].some(
        (key) => main.adapter?.[key] !== worker.adapter?.[key],
      )
    )
      differences.push('WebGPU 适配器')
    if (differences.length) issues.push('页面与 Worker 读数不同的项目有“' + differences.join('、') + '”。')
  }
  const { width, height, availWidth, availHeight, outerWidth, outerHeight, innerWidth, innerHeight } = bounds
  if (innerWidth > width || innerHeight > height)
    issues.push('网页可视区超出屏幕，请核对窗口大小和页面缩放。')
  if (outerWidth > availWidth || outerHeight > availHeight)
    issues.push('外窗超出可用区域，最大化和跨屏也可能产生这种情况。')
  if (main.lang && main.locale && main.lang.split('-')[0] !== main.locale.split('-')[0])
    issues.push('网页主语言和日期格式语言不同。请核对语言偏好或定位回退设置。')
  if (main.renderer && main.renderer2 && main.renderer !== main.renderer2)
    issues.push('WebGL 两个版本的渲染器不同。')
  const gpu = main.adapter
  if (webgpuOff) {
    if (![main,worker].every(x=>['无 WebGPU 接口','无适配器'].includes(x?.adapter?.state)))
      issues.push('未能确认页面和 Worker 都无法获得 WebGPU 适配器。')
    return issues
  }
  if (gpu?.state !== '可用')
    issues.push(
      'WebGPU ' +
        (gpu?.state || '未完成检测') +
        '。' +
        (warp ? '已配置 WARP 软件渲染。' : '') +
        '无法确认图形设备一致性。',
    )
  else if (!gpu.ready) issues.push('WebGPU 找到了适配器，但无法创建设备。')
  else if (gpu.fallback !== false) issues.push('WebGPU 未确认使用硬件适配器。')
  else if (graphicsStatus(main, null) === '厂商不同')
    issues.push('WebGL 与 WebGPU 的厂商标识不同。多显卡设备可能选择不同适配器。')
  return issues
}
