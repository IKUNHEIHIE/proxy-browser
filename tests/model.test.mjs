import test from 'node:test'
import assert from 'node:assert/strict'
import { exportConfig, readConfig, initialForm, prepare, pages, tags, summary } from '../frontend/model.mjs'
import { adapterProblem, graphicsStatus, compatibility, renderPath } from '../frontend/gpu.mjs'
import { engineAdvice, engineChoices, graphicsDefaults, review, previewRows, canvasMode, rtcMode } from '../frontend/model.mjs'
import { setupOptions, installSelected } from '../frontend/setup.mjs'
import { observations, parseBaseline, changes } from '../frontend/baseline.mjs'

test('local comparison includes both contexts and excludes private configuration', () => {
  const values = observations([
    { title: '文本宽度摘要', left: 'p', right: 'w' },
    { title: '时区', left: 'Asia/Shanghai' },
    { title: '位置', left: 'do not store' },
  ])
  assert.deepEqual(Object.values(values), ['p', 'w', 'Asia/Shanghai'])
  const saved = { code: 'AABB1234', time: 12, values }
  assert.deepEqual(parseBaseline(JSON.stringify(saved)), saved)
  assert.equal(parseBaseline(null), null)
  assert.throws(() => parseBaseline('null'))
  assert.throws(() => parseBaseline(JSON.stringify({ ...saved, values: { url: 'private' } })))
  assert.deepEqual(changes(values, values), [])
  assert.deepEqual(changes(values, { '文本宽度摘要': 'p', '时区': 'UTC' }), [
    ['文本宽度摘要 · Worker', 'w', '未取得'], ['时区', 'Asia/Shanghai', 'UTC'],
  ])
})

test('setup skips installed components and does not query unselected releases', async () => {
  const state = {
    fpKey: 'CMX 123', choices: [{ key: 'CMX 123', version: '123' }, { key: 'CFT 456', version: '456' }],
    corePath: 'xray.exe', core: 'Xray 1.2.3',
  }
  const calls = []
  const record = (...args) => calls.push(args)
  assert.deepEqual(setupOptions(state).map((o) => o.installed), ['123', '1.2.3', '456'])
  await installSelected(state, ['chromix', 'xray', 'testing'], record, record)
  await installSelected({ ...state, choices: [] }, [], record, record)
  assert.deepEqual(calls, [])
  assert.equal(setupOptions({ ...state, core: 'Xray 校验失败' })[1].installed, '')
})

test('setup continues after one failed download and retries only missing components', async () => {
  const state = { fpKey: 'CMX 123', choices: [] }
  const calls = []
  const steps = []
  async function rpc(op, data) {
    calls.push([op, data])
    if (op === 'install' && calls.length === 1) throw Error('offline')
    if (op === 'xrayLatest') return { version: '1.2.3' }
    if (op === 'catalog') return { version: '456' }
    return {}
  }
  const report = (item, index, total) => steps.push([item.id, index, total])
  const failed = await installSelected(state, ['chromix', 'xray', 'testing'], rpc, report)
  assert.deepEqual(failed, { chromix: 'offline' })
  assert.deepEqual(steps, [['chromix', 1, 3], ['xray', 2, 3], ['testing', 3, 3]])
  assert.deepEqual(await installSelected(state, Object.keys(failed), rpc, report), {})
  assert.deepEqual(calls, [
    ['install', { id: state.fpKey }], ['xrayLatest', undefined], ['xrayInstall', { key: '1.2.3' }],
    ['catalog', undefined], ['install', { id: '456' }], ['install', { id: state.fpKey }],
  ])
})

const db = {
  fpKey: 'CMX',
  legacyKey: 'FPC',
  choices: ['Chrome', 'CMX', 'FPC'].map((key) => ({ key })),
  nodes: [{ id: 'node' }],
  threads: [4, 8, 16],
  screens: ['1366x768', '1920x1080'],
  memorySizes: ['4', '8', '16', '32'],
  gpuModels: [{ name: 'NVIDIA GeForce RTX 5060 Laptop GPU', architecture: 'blackwell' }],
}
// Legacy format fixtures do not opt in to the 0.20 port guard.
const blank = () => ({...initialForm(db, {}, 'new', '*'),portGuard:false})
test('environment controls are checked on import and save, local records stay private',()=>{
  const catalog={...db,launchSwitches:['--disable-notifications','--disable-pinch']}
  const form={...blank(),cpu:'native',ram:'native',noWebGPU:true,preferGPU:true,dnt:'on',
    localName:'DESK-23',localMac:'02-aa-bb-12-34-56',portGuard:true,portAllow:'80,443，3000',
    launchOptions:'--disable-notifications\n--disable-pinch'}
  const p=prepare(form,'new',catalog)[1].profile
  assert.equal(p.localMac,'02-AA-BB-12-34-56')
  const config=exportConfig([p],catalog)
  assert.equal(config.format,'islet-12')
  assert.ok(!JSON.stringify(config).includes('DESK-23')&&!JSON.stringify(config).includes('AA-BB'))
  const saved=readConfig(config,catalog)[0]
  for(const k of ['cpu','ram','dnt','portAllow','portGuard','noWebGPU','preferGPU','launchOptions'])
    assert.equal(saved[k],p[k])
  assert.throws(()=>readConfig({...config,format:'islet-11'},catalog))
  const copied=initialForm(catalog,{...p,name:'old'},'copy','*')
  assert.ok(!copied.localName&&!copied.localMac)
  for(const patch of [{portAllow:'01'},{portAllow:'80,80'},{portAllow:'1-100'},{portAllow:'65536'},
    {portGuard:false},{noWebGPU:'false'},{launchOptions:'--remote-debugging-port=9222'},
    {launchOptions:'--disable-notifications --no-sandbox'},{preferGPU:true,noGPU:true},
    {dnt:'yes'},{localMac:'bad'},{localName:'x y'},{engine:'Chrome'}]){
    assert.throws(()=>prepare({...form,...patch},'new',catalog),JSON.stringify(patch))
    assert.throws(()=>readConfig({...config,items:[{...saved,...patch}]},catalog))
  }
})
test('disabling WebGPU still requires both contexts to have a known verdict',()=>{
  const unavailable={adapter:{state:'无适配器'}}
  const bounds={width:1200,height:800,availWidth:1200,availHeight:750,innerWidth:800,innerHeight:600,outerWidth:900,outerHeight:650}
  const issues=w=>compatibility(unavailable,w,bounds,false,true).filter(s=>s.includes('无法获得 WebGPU'))
  assert.equal(issues(unavailable).length,0)
  for(const state of ['可用','检测超时','查询失败'])assert.equal(issues({adapter:{state}}).length,1)
})
test('WebRTC defaults, legacy explicit choices, policy import and round trip', () => {
  for (const mode of ['new','many']) {
    const fresh=initialForm(db,{},mode,'*')
    assert.equal(rtcMode(fresh,false),'tcp')
    assert.equal(canvasMode(fresh,true),'frames')
    assert.equal(fresh.varyCanvas,false)
  }
  const old = initialForm(db,{engine:'CMX',name:'old',restrictRtc:false,varyCanvas:false},'edit','*')
  assert.equal(rtcMode(old,false),'native')
  assert.equal(rtcMode(old,true),'tcp')
  assert.equal(canvasMode(old,true),'native')
  const f = {...blank(),proxy:'node',canvasFrames:true,canvasAllow:'editor.example.com',varyCanvas:false,rtcPolicy:'relay',probeUdp:true}
  const p = prepare(f,'new',db)[1].profile
  const file = exportConfig([p],db)
  assert.equal(file.format,'islet-11')
  const item = readConfig(file,db)[0]
  assert.equal(rtcMode(item,true),'relay')
  assert.equal(canvasMode(item,true),'frames')
  assert.ok(item.probeUdp)
  assert.equal(item.canvasAllow,'editor.example.com')
  for (const invalid of ['*','https://bad.example','example.com:444','app.example/a','a..b','*.'+'example.com'])
    assert.throws(()=>prepare({...f,canvasAllow:invalid},'new',db))
  const udp = prepare({...f,rtcPolicy:'udp',turnIp:'9.9.9.9'},'new',db)[1].profile
  assert.equal(readConfig(exportConfig([udp],db),db)[0].turnIp,'9.9.9.9')
  for(const bad of ['', 'server.example.org', '999.0.1.0', '0.0.0.01', '9.9.9.9:3478', '127.0.0.1', '192.168.0.1'])
    assert.throws(()=>prepare({...f,rtcPolicy:'udp',turnIp:bad},'new',db))
  assert.throws(()=>readConfig({...file,format:'islet-10'},db))
  for (const patch of [{rtcPolicy:'unknown'},{rtcPolicy:'off'},{rtcPolicy:true},{probeUdp:'false'},
    {restrictRtc:false},{proxy:''},{canvasFrames:'true'},{blockCanvas:true},{varyCanvas:true}]){
    assert.throws(()=>readConfig({...file,items:[{...item,...patch}]},db))
    assert.throws(()=>prepare({...f,...patch},'new',db))
  }
})
test('new and bulk select the first available engine in dropdown order', () => {
  const keys = ['Edge', 'CFT 159', 'FPC', 'CFT 158', 'Chrome', 'CMX']
  const all = { ...db, choices: keys.map((key) => ({ key })) }
  const expected = ['CMX', 'Chrome', 'Edge', 'CFT 159', 'CFT 158']
  for (const mode of ['new', 'many']) {
    for (let i = 0; i <= expected.length; i++) {
      const available = { ...all, choices: all.choices.filter((c) => !expected.slice(0, i).includes(c.key)) }
      assert.deepEqual(engineChoices(available, mode).map((c) => c.key), expected.slice(i))
      const form = initialForm(available, {}, mode, '*')
      assert.equal(form.engine, expected[i] ?? '')
      assert.equal(form.warp, false)
      assert.equal(form.varyFonts, false)
      assert.equal(form.noGPU, false)
      assert.equal(form.colorProfile, i === 0 ? 'srgb' : '')
    }
  }
  assert.deepEqual(all.choices.map((c) => c.key), keys)
})
test('edits and copies keep the saved engine even if no longer installed', () => {
  for (const mode of ['copy', 'edit'])
    for (const engine of ['Chrome', 'FPC', 'CFT 150']) {
      const form = initialForm(db, { name: 'old', engine }, mode, '*')
      assert.equal(form.engine, engine)
      assert.equal(form.warp, false)
    }
})
test('new environments use IP location with prompt, edits and copies retain previous permissions', () => {
  for (const mode of ['new', 'many']) {
    const form = initialForm(db, {}, mode, '*')
    const saved = prepare({ ...form, name: 'A', names: 'A\nB' }, mode, db)[1]
    for (const profile of saved.items ?? [saved.profile]) {
      assert.equal(profile.geo, 'ip')
      assert.equal(profile.geoAllow, false)
    }
  }
  for (const mode of ['edit', 'copy']) {
    assert.equal(initialForm(db, { name: 'old' }, mode, '*').geo, '')
    assert.equal(initialForm(db, { name: 'old', geo: 'block' }, mode, '*').geo, 'block')
    assert.equal(initialForm(db, { name: 'old', geo: 'ip', geoAllow: true }, mode, '*').geoAllow, true)
  }
})
test('locked proxy cannot be removed accidentally, downgrade fails', () => {
  for (const proxy of ['system', ''])
    assert.throws(() => prepare({ ...blank(), requireProxy: true, proxy }, 'new', db))
  const p = prepare({ ...blank(), canvasFrames:false, requireProxy: true, proxy: 'node', restrictRtc: false }, 'new', db)[1]
    .profile
  assert.ok(p.requireProxy && p.restrictRtc)
  const file = exportConfig([p], db)
  assert.equal(file.format, 'islet-9')
  assert.ok(readConfig(file, db)[0].requireProxy)
  assert.throws(() => readConfig({ ...file, format: 'islet-8' }, db))
  for (const patch of [{ proxy: '' }, { restrictRtc: false }, { requireProxy: 'true' }])
    assert.throws(() => readConfig({ ...file, items: [{ ...p, ...patch }] }, db))
})
test('compatibility observations are independent of explicit settings', () => {
  const bounds = {
    width: 1280,
    height: 720,
    availWidth: 1280,
    availHeight: 672,
    innerWidth: 1200,
    innerHeight: 550,
    outerWidth: 1260,
    outerHeight: 660,
  }
  const sample = { lang: 'ja-JP', locale: 'ja', adapter: { state: '可用', ready: true, fallback: false } }
  assert.deepEqual(compatibility(sample, sample, bounds, false), [])
  const bad = { ...sample, locale: 'zh-CN', adapter: { state: '无适配器' } }
  const issues = compatibility(bad, sample, { ...bounds, innerHeight: 800, outerHeight: 900 }, true)
  for (const text of ['Worker', '可视区', '外窗', '日期格式', 'WARP'])
    assert.ok(issues.some((x) => x.includes(text)))
  assert.ok(compatibility(sample, null, bounds, false).length)
  const device = { ...sample, adapter: { ...sample.adapter, ready: false } }
  assert.ok(compatibility(device, device, bounds, false).some((x) => x.includes('创建设备')))
})
test('engine reminders compare numeric versions without claiming patch status', () => {
  const pinned = { key: 'CFT 109.0.0.9', pinned: true, version: '109.0.0.9' }
  assert.match(engineAdvice(pinned, [], '109.0.0.10'), /低于/)
  assert.match(
    engineAdvice({ ...pinned, key: 'CMX' }, [{ key: 'Chrome', version: '110.1.2.3' }]),
    /主版本低于/,
  )
  assert.ok(!engineAdvice({ key: 'Chrome' }, []))
})
test('location modes round-trip, keep manual coordinates out of other modes and preserve old formats', () => {
  const p = {
    ...blank(),
    canvasFrames:false,
    engine: 'CMX',
    geo: 'custom',
    geoAllow: true,
    latitude: '-90',
    longitude: '180',
    accuracy: '1000',
  }
  const custom = prepare(p, 'new', db)[1].profile
  assert.equal(custom.geoAllow, true)
  const file = exportConfig(
    [
      custom,
      { ...custom, geo: 'ip' },
      { ...custom, geo: 'block' },
      prepare({ ...blank(), canvasFrames:false, geo: '' }, 'new', db)[1].profile,
    ],
    db,
  )
  assert.equal(file.format, 'islet-8')
  const [first, ip, blocked, plain] = readConfig(JSON.parse(JSON.stringify(file)), db)
  assert.equal(first.latitude, '-90')
  assert.equal(first.longitude, '180')
  assert.equal(first.accuracy, '1000')
  assert.equal(ip.geoAllow, true)
  assert.ok(!('geoAllow' in blocked))
  for (const entry of [ip, blocked, plain])
    for (const k of ['latitude', 'longitude', 'accuracy']) assert.ok(!(k in entry))
  assert.ok(!('geo' in plain))
  assert.throws(() => readConfig({ ...file, format: 'islet-7' }, db))
  for (const patch of [
    { latitude: '90.01' },
    { latitude: '' },
    { longitude: '-181' },
    { accuracy: '0' },
    { longitude: '1e3' },
    { geo: 'invalid' },
    { geo: 'ip' },
    { geoAllow: 'true' },
  ])
    assert.throws(() => readConfig({ ...file, items: [{ ...first, ...patch }] }, db))
})
// Older fixtures start from system Chrome with manual locale settings.
const profile = (patch) =>
  prepare({ ...blank(), canvasFrames:false, engine: 'Chrome', ...graphicsDefaults('Chrome', db),
    ipLang: false, ipZone: false, geo: '', ...patch }, 'new', db)[1].profile

test('new profiles follow IP where supported and older profiles retain manual preferences', () => {
  const fresh = blank()
  const chrome = prepare({ ...fresh, engine: 'Chrome', ...graphicsDefaults('Chrome', db) }, 'new', db)[1].profile
  assert.equal(chrome.ipLang, true)
  assert.ok(!('ipZone' in chrome))
  const cmx = prepare(fresh, 'new', db)[1].profile
  assert.ok(cmx.ipLang && cmx.ipZone)
  const old = initialForm(db, { engine: 'CMX', lang: 'en-GB', timezone: 'Europe/London' }, 'edit', '*')
  assert.ok(!old.ipLang && !old.ipZone)
  assert.equal(old.lang, 'en-GB')
  const many = initialForm(db, {}, 'many', '*')
  const items = prepare(
    { ...many, engine: 'CMX', names: 'A\nB', ipLang: false, lang: 'ja-JP' },
    'many',
    db,
  )[1].items
  assert.ok(items.every((p) => p.ipZone && !p.ipLang && p.lang === 'ja-JP'))
})

test('islet-7 retains manual fallback and hardware, rejects incompatible modes', () => {
  const p = profile({
    engine: 'CMX',
    gpuModel: db.gpuModels[0].name,
    lang: 'ko-KR',
    ipLang: true,
    ipZone: true,
  })
  const file = exportConfig([p, profile({})], db)
  assert.equal(file.format, 'islet-7')
  const [entry] = readConfig(JSON.parse(JSON.stringify(file)), db)
  assert.equal(entry.lang, 'ko-KR')
  assert.equal(entry.gpuModel, p.gpuModel)
  assert.ok(entry.ipZone && entry.ipLang)
  assert.throws(() => readConfig({ ...file, format: 'islet-6' }, db))
  for (const invalid of [{ ipLang: 'false' }, { ipZone: 1 }, { engine: 'Chrome', ipZone: true }])
    assert.throws(() => readConfig({ ...file, items: [{ network: 'direct', ...invalid }] }, db))
})

test('hardware selection round trips in islet-6 with older profile types', () => {
  const gpuModel = db.gpuModels[0].name
  const p = profile({ engine: 'CMX', gpuModel })
  const file = JSON.parse(
    JSON.stringify(exportConfig([p, profile({ engine: 'FPC' }), profile({ warp: true })], db)),
  )
  assert.equal(file.format, 'islet-6')
  const copy = initialForm(db, readConfig(file, db)[0], 'copy', '*')
  assert.equal(copy.gpuModel, gpuModel)
  assert.equal(copy.warp, false)
  assert.throws(() => readConfig(file, { ...db, gpuModels: [] }))
  assert.throws(() => readConfig({ ...file, format: 'islet-5' }, db))
  for (const patch of [
    { engine: 'Chrome' },
    { warp: true },
    { noGL: true },
    { strictGL: true },
    { noGPU: true },
    { gpuModel: 'invalid' },
  ]) {
    assert.throws(() => profile({ ...p, ...patch }))
  }
})
test('hardware checks reject incomplete or incompatible WebGPU readouts', () => {
  const model = db.gpuModels[0]
  const info = { state: '可用', vendor: 'nvidia', architecture: 'blackwell', fallback: false, ready: true }
  assert.equal(adapterProblem(info, model), '')
  for (const patch of [
    { vendor: 'amd' },
    { architecture: 'ampere' },
    { description: 'another model' },
    { device: 'different ID' },
    { ready: false },
    { fallback: true },
    { fallback: undefined },
    { state: '无适配器' },
  ]) {
    assert.ok(adapterProblem({ ...info, ...patch }, model))
  }
  const renderer = 'ANGLE (NVIDIA, ' + model.name + ' Direct3D11 vs_5_0 ps_5_0, D3D11)'
  const sample = {
    adapter: info,
    renderer,
    renderer2: renderer,
    webglVendor: 'Google Inc. (NVIDIA)',
    webgl2Vendor: 'Google Inc. (NVIDIA)',
  }
  assert.equal(graphicsStatus(sample, model), '型号与架构相容')
  assert.notEqual(graphicsStatus({ ...sample, renderer2: 'other' }, model), '型号与架构相容')
  assert.notEqual(graphicsStatus({ ...sample, webglVendor: 'other' }, model), '型号与架构相容')
})

test('graphics presets round-trip with mixed engines and stay out of older formats', () => {
  const p = profile({ engine: 'CMX', warp: true, colorProfile: 'srgb' })
  const config = exportConfig([p, profile({ engine: 'FPC' }), profile({ colorProfile: 'hdr10' })], db)
  assert.equal(config.format, 'islet-5')
  const items = readConfig(JSON.parse(JSON.stringify(config)), db)
  assert.equal(items[0].warp, true)
  assert.equal(items[0].colorProfile, 'srgb')
  assert.equal(items[2].colorProfile, 'hdr10')
  assert.ok(!('warp' in items[1]))
  assert.throws(() => readConfig({ ...config, format: 'islet-4' }, db))
  const copy = initialForm(db, { ...p, name: 'Graphics' }, 'copy', '*')
  assert.ok(copy.warp && copy.colorProfile === 'srgb')
})
test('new Chromix profiles use automatic rendering and system fonts, old settings survive', () => {
  const only = { ...db, choices: [{ key: 'CMX' }] }
  const fresh = initialForm(only, {}, 'new', '*')
  assert.ok(!fresh.warp && !fresh.varyFonts && fresh.colorProfile === 'srgb')
  for (const mode of ['edit', 'copy']) {
    const saved = initialForm(only, { name: 'prior', engine: 'CMX', warp: true, varyFonts: true }, mode, '*')
    assert.ok(saved.warp && saved.varyFonts)
  }
  const old = initialForm(only, { id: 'x', engine: 'CMX' }, 'edit', '*')
  assert.ok(!old.warp && !old.colorProfile)
  assert.equal(exportConfig([profile({ engine: 'CMX' })], db).format, 'islet-4')
})
test('reject conflicting graphics controls or unsupported output profiles', () => {
  for (const patch of [
    { strictGL: true },
    { noGL: true },
    { noGPU: true },
    { engine: 'FPC' },
    { colorProfile: 'bad' },
  ]) {
    assert.throws(() => profile({ warp: true, ...patch }))
  }
  const file = { format: 'islet-5', items: [{ network: 'direct', warp: 'true', colorProfile: 'p3' }] }
  assert.throws(() => readConfig(file, db))
})

test('daily defaults and tags', () => {
  const p = profile({})
  assert.equal(p.network, 'system')
  assert.equal(p.proxy, '')
  assert.ok(p.blockDevices && p.blockXR && p.restrictRtc)
  assert.ok(!p.blockCanvas && !p.noGL && !p.noGPU)
  assert.equal(p.group, '')
  assert.deepEqual(tags({ tags: '日常，测试,开发 文档' }), ['日常', '测试', '开发', '文档'])
})
test('tab restore defaults on, keeps opt-out and never exports session data', () => {
  for (const mode of ['new', 'many', 'edit']) assert.equal(initialForm(db, {}, mode, '*').restoreTabs, true)
  const p = profile({restoreTabs: false})
  const file = exportConfig([{...p, sessionTabs: ['sensitive']}], db)
  assert.ok(!JSON.stringify(file).includes('sensitive'))
  assert.equal(readConfig(file, db)[0].restoreTabs, false)
  assert.equal(initialForm(db, p, 'copy', '*').restoreTabs, false)
  assert.throws(() => readConfig({...file, items:[{...p, restoreTabs:'false'}]}, db))
})
test('normalize and validate start pages', () => {
  assert.deepEqual(pages('example.org\nhttps://example.org/\nlocalhost:8080/a'), {
    urls: ['https://example.org/', 'https://localhost:8080/a'],
  })
  for (const v of [
    'file:///a',
    'https://a:b@example.org',
    'https://example.org/\\x',
    Array.from({ length: 13 }, (_, i) => 'example.org/' + i).join('\n'),
  ])
    assert.ok(pages(v).error)
})
test('validate inline proxies and batch names before submission', () => {
  assert.throws(() => profile({ proxy: 'inline' }))
  const [op, data] = prepare(
    { ...blank(), names: ' A \n\nB', proxy: 'inline', link: ' socks5://127.0.0.1:1 ', restrictRtc: false },
    'many',
    db,
  )
  assert.equal(op, 'add')
  assert.equal(data.link, 'socks5://127.0.0.1:1')
  assert.deepEqual(
    data.items.map((p) => p.name),
    ['A', 'B'],
  )
  assert.ok(data.items.every((p) => p.restrictRtc && !p.proxy && !('link' in p)))
  assert.throws(() => prepare({ ...blank(), names: 'A\n'.repeat(201) }, 'many', db))
})
test('round-trip four config formats and omit workspace-only fields', () => {
  for (const [i, p] of [
    profile({ proxy: '' }),
    profile({}),
    profile({ engine: 'FPC' }),
    profile({ engine: 'CMX', ram: '16' }),
  ].entries()) {
    const config = exportConfig([{ ...p, id: 'old', seed: 123, secret: 'private', last: 'yesterday' }], db)
    assert.equal(config.format, 'islet-' + (i + 1))
    const [item] = readConfig(JSON.parse(JSON.stringify(config)), db)
    for (const key of ['id', 'seed', 'secret', 'last']) assert.ok(!(key in item))
    assert.equal(item.engine, p.engine)
    assert.equal(item.ram, p.ram)
  }
})
test('reject missing proxy, missing browser and malformed imports', () => {
  const proxy = exportConfig([profile({ proxy: 'node' })], db)
  assert.throws(() => readConfig(proxy, { ...db, nodes: [] }))
  assert.throws(() => readConfig(exportConfig([profile({ engine: 'CMX' })], db), { ...db, choices: [] }))
  for (const x of [
    { format: 'other', items: [{}] },
    { format: 'islet-1', items: [] },
    { format: 'islet-2', items: [{}] },
    { format: 'islet-3', items: [null] },
  ])
    assert.throws(() => readConfig(x, db))
})
test('copy retains preferences without reusing an ID or sending incompatible fields to Chrome', () => {
  const p = {
    ...profile({ engine: 'CMX', screen: '1920x1080', ram: '16', proxy: 'node' }),
    id: 'old',
    name: '测试',
    seed: 8,
  }
  const copy = initialForm(db, p, 'copy', '*')
  assert.equal(copy.id, '')
  assert.equal(copy.proxy, 'node')
  const output = profile({ ...copy, engine: 'Chrome' })
  for (const key of ['seed', 'screen', 'ram', 'varyFonts']) assert.ok(!(key in output))
  assert.equal(summary(p, db).ram, '16 GiB')
  assert.equal(summary({ ...p, rotate: true }, db).threads, '随机固定')
})

test('preview renders the pending seed without changing locked dimensions', () => {
  const f = { ...blank(), seed: 1, id: 'A', rotate: true }
  const draft = {seed:8,deviceName:'DESKTOP-0000001',mac:'02-11-22-33-44-55'}
  const rows = Object.fromEntries(previewRows(f,db,draft))
  assert.equal(rows['逻辑处理器'],'16')
  assert.equal(rows['内存'],'32 GiB')
  assert.equal(rows['屏幕'],'1366 × 768')
  assert.equal(rows['MAC 地址'],draft.mac)
  const fixed = summary({...f,cpu:'4',ram:'8',screen:'1920x1080'},db,draft)
  assert.deepEqual(fixed,{threads:4,screen:'1920 × 1080',ram:'8 GiB'})
  assert.equal(f.seed,1)
})
test('live review locates blocking conflicts and separates advisory notices', () => {
  assert.deepEqual(review(blank(),db),[])
  const f = {...blank(), requireProxy:true, warp:true, noGPU:true, geo:'custom',latitude:'-91',urls:'file:///x'}
  assert.deepEqual(review(f,db).filter(p=>p.block).map(p=>p.tab), [1,2,1,3])
  assert.deepEqual(review({...blank(),canvasFrames:false,varyCanvas:true,blockCanvas:true},db).map(p=>p.block), [false])
})
test('render path separates software, partial, unavailable and hardware observations', () => {
  const gpu = 'ANGLE (NVIDIA, GeForce, D3D11)'
  for (const name of ['Microsoft Basic Render Driver', 'ANGLE (Google, SwiftShader Device)', 'llvmpipe']) {
    assert.equal(renderPath({ renderer: name, renderer2: name }), '软件渲染')
    assert.equal(renderPath({ renderer: name, renderer2: gpu }), '渲染路径不同')
  }
  assert.equal(renderPath({ renderer: gpu, renderer2: gpu }), '硬件渲染迹象')
  assert.equal(renderPath({ renderer: gpu }), '无法确认')
  assert.equal(renderPath({ webgl: '不可用', webgl2: '不可用' }), 'WebGL 不可用')
  assert.equal(renderPath({ adapter: { ready: true, fallback: false } }), '无法确认')
  assert.equal(renderPath(null), '未检测')
})
test('privacy restrictions round trip without copying device records', () => {
  const p={...profile({blockMic:true, blockCamera:true, blockLan:true}),deviceName:'private',mac:'private',history:[{}]}
  const file=exportConfig([p],db)
  assert.equal(file.format,'islet-10')
  assert.ok(!JSON.stringify(file).includes('private'))
  const [copy]=readConfig(file,db)
  assert.ok(copy.blockMic && copy.blockCamera && copy.blockLan)
  assert.throws(()=>readConfig({...file,format:'islet-9'},db))
  assert.throws(()=>readConfig({...file,items:[{...copy,blockLan:'true'}]},db))
})

import {preset,preferences,numberedNames,batchRows,batchPlan,conflicts,routeHistory} from '../frontend/editorLogic.mjs'

test('daily preset matches new profiles and preserves legacy port settings',()=>{
  for(const engine of ['Chrome','CMX'])for(const mode of ['new','many']){
    const f=initialForm(db,{engine},mode,'*')
    for(const [key,v] of Object.entries(preset(engine,db)))assert.equal(f[key],v,key)
    assert.ok(f.portGuard&&!f.skipNetwork)
  }
  for(const mode of ['edit','copy'])assert.equal(initialForm(db,{name:'old'},mode,'*').portGuard,false)
})
test('private and developer presets exclude automatic checks, sensitive values and route data',()=>{
  for(const key of ['private','dev']){
    const f={...blank(),...preset('CMX',db,key),alias:'sensitive',link:'secret',localName:'private'}
    const profile=prepare(f,'new',db)[1].profile
    assert.ok(profile.skipNetwork&&!profile.ipLang&&!profile.ipZone)
    assert.equal(!!profile.portGuard,key==='private')
    const file=exportConfig([profile],db)
    assert.equal(file.format,'islet-13')
    assert.ok(readConfig(file,db)[0].skipNetwork)
    assert.throws(()=>readConfig({...file,format:'islet-12'},db))
    const clean=preferences({...f,geo:'custom',rtcPolicy:'udp'},db)
    for(const field of ['proxy','alias','link','urls','deviceName','localName','seed','latitude','turnIp','portAllow'])assert.ok(!(field in clean))
    assert.equal(clean.geo,'block')
    assert.equal(clean.rtcPolicy,'off')
  }
})
test('preview applies assignments by name after reorder and never falls back on missing routes',()=>{
  const catalog={...db,profiles:[]}
  const form={...blank(),names:numberedNames('Work',2)}
  const rows=batchRows(form)
  const choices={[rows[0].key]:'node'}
  const reversed={...form,names:'Work-002\nWork-001'}
  const result=batchPlan(reversed,catalog,choices)
  assert.equal(result.items[0].network,'system')
  assert.ok(result.items[1].proxy==='node'&&result.items[1].requireProxy)
  assert.throws(()=>batchPlan(form,{...catalog,nodes:[]},choices))
  assert.throws(()=>batchPlan({...form,names:'A\nA'},catalog,choices))
  assert.throws(()=>numberedNames('test',201))
  assert.throws(()=>batchPlan({...form,requireProxy:true},catalog,choices))
})
test('history hints distinguish reused nodes and matched IPs',()=>{
  const projects={profiles:[{id:'a',proxy:'n',name:'A'},{id:'b',proxy:'m',name:'B'}],
    exits:{a:{v4:'1.1.1.1'},b:{v4:'1.1.1.1'}}}
  assert.deepEqual(conflicts(projects,{ip:'1.1.1.1'},'b'),['A'])
  const rows=batchRows({names:'A\nB'})
  assert.equal(routeHistory(projects,rows,{},'n')('n'),'共用节点')
  assert.equal(routeHistory(projects,rows,{[rows[1].key]:'m'},'n')('n'),'历史出口重复')
})
