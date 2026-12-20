// Only injected by tests/UI.cs, against a throwaway workspace.
;(async () => {
  const $ = (s) => document.querySelector(s)
  const pause = (ms) => new Promise((resolve) => setTimeout(resolve, ms))
  function verify(ok, reason) {
    if (!ok) throw Error(reason)
  }
  async function wait(s) {
    for (let i = 0; i < 80; i++) {
      if ($(s)) return $(s)
      await pause(35)
    }
    throw Error('Missing ' + s + ' ' + ($('.fui-MessageBar')?.innerText || ''))
  }
  async function click(s) {
    ;(await wait(s)).click()
    await pause(70)
  }
  const act = (a) => click('[data-a="' + a + '"]'),
    tab = (i) => click('[data-step="' + i + '"]')
  const field = (k) => 'form [name="' + k + '"]'
  async function fill(k, value) {
    const el = await wait(field(k))
    Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set.call(el, value)
    el.dispatchEvent(new Event(el.tagName === 'SELECT' ? 'change' : 'input', { bubbles: true }))
    await pause(50)
  }
  async function expand(part) {
    const button = '[data-part="' + part + '"] button'
    if ((await wait(button)).getAttribute('aria-expanded') !== 'true') await click(button)
  }
  function preview() {
    return Object.fromEntries(
      Array.from(document.querySelectorAll('[data-preview]'), (el) => [el.dataset.preview, el.textContent]),
    )
  }
  async function generate() {
    await wait('[data-a=generate]:not(:disabled)')
    const before = preview()
    await act('generate')
    await wait('[data-a=generate]:not(:disabled)')
    const after = preview()
    verify(
      after['指纹编号'] !== before['指纹编号'] &&
        after['MAC 地址'].startsWith('02-') &&
        after['设备名称'].startsWith('DESKTOP-') &&
        $('.draft del'),
      'draft changes and comparison',
    )
    return after
  }
  function savedAs(p, d) {
    const r = p.history[0]
    verify(
      r.cpu === d['逻辑处理器'] && r.screen.replace('x', ' × ') === d['屏幕'] && r.ram + ' GiB' === d['内存'],
      'committed hardware values',
    )
    verify(
      String(p.seed) === d['指纹编号'] && p.mac === d['MAC 地址'] && p.deviceName === d['设备名称'],
      'draft persisted',
    )
  }
  async function save() {
    await click('form button[type=submit]')
    for (let i = 0; i < 100 && $('form'); i++) await pause(35)
    verify(!$('form'), 'Save ' + $('.fui-DialogSurface')?.innerText)
    await wait('button[data-a=new]:not(:disabled)')
    await pause(100)
  }
  async function rpc(op, data = {}) {
    const res = await fetch('/rpc', {
      method: 'POST',
      headers: { 'X-Islet': location.hash.slice(1), 'Content-Type': 'application/json' },
      body: JSON.stringify({ op, ...data }),
    })
    const r = await res.json()
    if (r.error) throw Error(r.error)
    return r
  }
  const violations = new Set()
  document.addEventListener('securitypolicyviolation', (e) =>
    violations.add(e.violatedDirective + ' ' + e.sourceFile + ':' + e.lineNumber),
  )
  try {
    await wait('.shell')
    await pause(160)
    verify(getComputedStyle($('.shell')).display === 'grid', 'CSS')
    if (testView === 'setup') {
      await wait('[data-dialog=setup]')
      verify(
        $('[name=chromix]').checked && $('[name=xray]').checked && !$('[name=testing]').checked,
        'optional defaults',
      )
      verify((await rpc('state')).setupNeeded, 'first run')
      await act('skipSetup')
      verify(!(await rpc('state')).setupNeeded && !$('[data-dialog=setup]'), 'skip setup')
      await act('about')
      await act('setup')
      await click('[name=chromix]')
      await click('[name=xray]')
      verify(!$('[data-a=skipSetup]'), 'no downloads selected')
      await act('startSetup')
      verify(!$('[data-dialog=setup]'), 'open without downloads')
      await act('about')
      await act('setup')
      await pause(350)
      verify(!violations.size, 'CSP ' + [...violations].join(','))
      await rpc('group', { name: 'UI-PASS' })
      return
    }
    if (testView === 'diagnose') {
      await act('new')
      await fill('template', 'dev')
      await click('[aria-label="更多创建选项"]')
      await act('saveAgain')
      await wait('[data-dialog=new] button[data-a=generate]:not(:disabled)')
      for (let i = 0; i < 60 && (await rpc('state')).profiles.length !== 1; i++) await pause(100)
      verify((await rpc('state')).profiles[0].skipNetwork, 'saved dev preset')
      await fill('name', 'second')
      await fill('template', 'private')
      await click('[aria-label="更多创建选项"]')
      await act('saveInspect')
      for (let i = 0; i < 110 && !(await rpc('live')).live.length; i++) await pause(100)
      const state = await rpc('state')
      verify(
        state.profiles.length === 2 &&
          state.profiles[0].name === 'second' &&
          state.live[0] === state.profiles[0].id,
        'created id and diagnostic launch',
      )
      verify(
        state.profiles[0].geo === 'block' && state.profiles[0].skipNetwork && state.profiles[0].blockCamera,
        'private preset',
      )
      await pause(1400)
      await rpc('close', { ids: state.live })
      for (let i = 0; i < 130; i++) {
        const status = await rpc('live')
        if (!status.live.length && !Object.keys(status.jobs).length) break
        await pause(100)
      }
      await rpc('group', { name: 'UI-PASS' })
      return
    }
    if (testView === 'launch') {
      await act('new')
      verify($(field('engine')).value === (await rpc('state')).fpKey, 'Chromix default')
      const actualDraft = await generate()
      await fill('name', '本地硬件验证')
      await tab(1)
      verify($(field('lang')).value === 'ip' && $(field('timezone')).value === 'ip', 'locale defaults')
      await fill('lang', 'ja-JP')
      await fill('timezone', 'Asia/Tokyo')
      await act('geo-custom')
      await fill('latitude', '35.681236')
      await fill('longitude', '139.767125')
      await tab(3)
      await fill('webglMode', 'hardware')
      await act('saveOpen')
      for (let i = 0; i < 100 && $('form'); i++) await pause(55)
      verify(!$('form'), 'launch save ' + $('.panelFooter')?.innerText)
      await wait('button[data-a=new]:not(:disabled)')
      savedAs((await rpc('state')).profiles[0], actualDraft)
      verify((await rpc('state')).profiles[0].gpuModel, 'model required')

      for (let i = 0; i < 70 && !$('[data-a=close]'); i++) await pause(100)
      verify(
        $('[data-a=close]'),
        'launch failed ' +
          Array.from(document.querySelectorAll('.fui-Toast'))
            .map((e) => e.innerText)
            .join(' '),
      )
      await pause(1800)
      await act('close')
      for (let i = 0; i < 60 && (await rpc('live')).live.length; i++) await pause(100)
      verify(!(await rpc('live')).live.length, 'test environment still open')
      const id = (await rpc('state')).profiles[0].id
      for (let i = 0; i < 100 && (await rpc('live')).jobs[id]; i++) await pause(100)
      verify((await rpc('snapshots', { id })).items.length === 1, 'automatic backup after clean exit')
      await wait('button[data-a=open]:not(:disabled)')
      await act('more')
      await act('snapshots')
      await act('restoreSnapshot')
      await save()
      for (let i = 0; i < 100 && (await rpc('live')).jobs[id]; i++) await pause(100)
      verify((await rpc('snapshots', { id })).items.length === 2, 'before restore snapshot')
      verify((await rpc('live')).notices[id]?.includes('已恢复浏览器资料'), 'restored real profile')
      await rpc('group', { name: 'UI-PASS' })
      return
    }
    if (testView !== 'empty' && !sessionStorage.preview) {
      await act('new')
      const state = await rpc('state')
      const expected = [
        state.fpKey,
        'Chrome',
        'Edge',
        ...state.choices.map((c) => c.key).filter((k) => k.startsWith('CFT ')),
      ].filter((k) => state.choices.some((c) => c.key === k))
      const dropdown = await wait(field('engine'))
      verify(Array.from(dropdown.options, (o) => o.value).join('|') === expected.join('|'), 'engine order')
      verify(dropdown.value === expected[0], 'new engine default')
      await fill('engine', 'Chrome')
      verify((await wait('[data-a=daily]')).disabled, 'preset')
      await fill('name', '产品验收')
      await fill('group', '产品研发')
      await expand('meta')
      await fill('tags', '测试,桌面端')
      await tab(1)
      verify($(field('proxy')).value.includes('跟随系统'), 'network')
      await act('addRoute')
      verify($(field('requireProxy')).checked, 'automatic route lock')
      await fill('nodeName', '本地测试代理')
      await fill('link', 'socks5://127.0.0.1:1')
      await tab(4)
      verify($(field('restoreTabs')).checked, 'resume tabs default')
      await click(field('restoreTabs'))
      await fill('urls', 'example.org\nhttps://example.org/')
      await tab(1)
      verify(
        $(field('rtcMode')).value === 'tcp' && $(field('rtcMode')).querySelector('[value=native]').disabled,

        'privacy defaults',
      )
      await fill('rtcMode', 'relay')
      await click(field('probeUdp'))
      await fill('rtcMode', 'off')
      verify(!$(field('probeUdp')), 'RTC off skips UDP')
      await fill('rtcMode', 'udp')
      await fill('turnIp', '9.9.9.9')
      verify($('.summary').innerText.includes('9.9.9.9:3478'), 'UDP summary')
      await fill('rtcMode', 'relay')
      await click(field('probeUdp'))
      await tab(3)
      await expand('canvas')
      await expand('permissions')
      verify($(field('blockDevices')).checked && $(field('canvasMode')).value === 'frames', 'device defaults')
      await fill('canvasAllow', 'editor.example.com')
      verify($('.summary').innerText.includes('1 个域名'), 'canvas exception summary')
      await tab(1)
      verify($(field('portGuard')).checked, 'guard default')
      await fill('portAllow', '3000,8080')
      await tab(3)
      await fill('dnt', 'on')
      await fill('webGPU', 'off')
      await act('privacyOn')
      verify($(field('noGL')).disabled && $(field('strictGL')).checked, 'strict')

      verify($(field('acceleration')).disabled, 'GPU')
      await tab(4)
      await fill('launchOptions', '--disable-notifications')
      await save()
      const db = await rpc('state'),
        first = db.profiles[0]
      verify(
        first.engine === 'Chrome' &&
          !first.warp &&
          !first.restoreTabs &&
          first.urls === 'https://example.org/' &&
          first.group === '产品研发' &&
          first.proxy === db.nodes[0].id &&
          first.requireProxy &&
          first.verifyRoute &&
          first.geo === 'ip' &&
          first.geoAllow === false &&
          first.blockCanvas &&
          first.noWebGPU &&
          first.portGuard &&
          first.portAllow === '3000,8080' &&
          first.dnt === 'on' &&
          first.launchOptions === '--disable-notifications' &&
          !first.canvasFrames &&
          !first.canvasAllow &&
          first.rtcPolicy === 'relay' &&
          first.probeUdp &&
          !first.turnIp &&
          first.ipLang &&
          !first.ipZone,
        'saved profile ' + JSON.stringify(first),
      )
      await act('more')
      await act('snapshots')
      verify((await wait('.popup')).innerText.includes('浏览器资料'), 'snapshot dialog')
      await act('cancel')
      await act('more')
      await act('edit')
      await expand('meta')
      await fill('note', '桌面端功能核对')
      await save()
      await act('more')
      await act('copy')
      verify($(field('engine')).value === 'Chrome', 'copy keeps Chrome')
      await fill('name', '英文站点验证')
      await act('daily')
      await tab(1)
      verify($(field('requireProxy')).checked, 'copy lock')
      await click(field('requireProxy'))
      await click(field('proxy'))
      await click('[data-route=direct]')

      await fill('lang', 'en-US')
      await save()
      const copy = (await rpc('state')).profiles[0]
      verify(
        copy.id !== first.id &&
          copy.network === 'direct' &&
          !copy.proxy &&
          !copy.strictGL &&
          copy.lang === 'en-US' &&
          !copy.ipLang,
        'copy',
      )
      await act('bulk')
      await act('many')
      verify($(field('engine')).value === expected[0], 'bulk engine default')
      await fill('names', '品牌素材库\n设计协作')
      const firstDraft = await generate()
      await fill('group', '设计资源')
      await expand('meta')
      await fill('tags', '设计')
      await tab(3)
      await expand('canvas')
      verify(!$(field('varyFonts')).checked && !$(field('webglMode')).value, 'native defaults')
      await click(field('varyFonts'))
      await fill('webglMode', 'warp')
      await act('nativeGraphics')
      verify(
        !$(field('varyFonts')).checked && !$(field('webglMode')).value,
        'restore native graphics and fonts',
      )
      await fill('webglMode', 'warp')
      await tab(1)
      verify(
        $('[data-a="geo-ip"]').getAttribute('aria-selected') === 'true' && $('input[value=ask]').checked,
        'batch IP location default',
      )
      await tab(3)
      verify($(field('webglMode')).value === 'warp' && $(field('noGL')).disabled, 'WARP preset')
      await fill('colorProfile', 'p3')

      verify($(field('acceleration')).disabled, 'WARP and noGPU')
      await click('form button[type=submit]')
      await wait('.plan')
      await save()
      const daily = (await rpc('state')).profiles.filter((p) => p.group === '设计资源')
      savedAs(
        daily.find((p) => p.name === '品牌素材库'),
        firstDraft,
      )
      verify(daily[0].mac !== daily[1].mac, 'batch distinct device records')
      verify(
        daily.length === 2 &&
          daily.every(
            (p) =>
              p.engine === expected[0] &&
              p.network === 'system' &&
              p.geo === 'ip' &&
              p.geoAllow === false &&
              p.blockXR &&
              p.restrictRtc &&
              !p.noGL &&
              p.warp &&
              p.colorProfile === 'p3',
          ),
        'bulk',
      )
      await click('[aria-label="全选本页"]')
      verify($('.batch').innerText.includes('4'), 'select all')
      await act('export')
      let downloaded
      const clickLink = HTMLAnchorElement.prototype.click

      // Capture the generated Blob without opening a native save dialog.
      const create = URL.createObjectURL
      URL.createObjectURL = (blob) => {
        downloaded = blob.text()
        return create.call(URL, blob)
      }
      HTMLAnchorElement.prototype.click = () => {}
      await save()
      HTMLAnchorElement.prototype.click = clickLink
      URL.createObjectURL = create
      const config = JSON.parse(await downloaded)
      verify(
        config.format === 'islet-13' &&
          config.items.some((p) => p.probeUdp && p.rtcPolicy === 'relay') &&
          config.items.length === 4 &&
          !('id' in config.items[0]) &&
          config.items[0].geo === 'ip' &&
          !('latitude' in config.items[0]),
        'export',
      )
      await click('[aria-label="清空选择"]')
      const input = $('input[type=file]'),
        transfer = new DataTransfer()
      transfer.items.add(
        new File(
          [JSON.stringify({ ...config, items: [{ ...config.items[0], name: '设计交付' }] })],
          'test.json',
          { type: 'application/json' },
        ),
      )
      input.files = transfer.files
      input.dispatchEvent(new Event('change', { bubbles: true }))
      await wait('[data-dialog=import] .fui-Card')
      await save()
      const imported = (await rpc('state')).profiles[0]
      verify(
        imported.name === '设计交付' &&
          imported.warp &&
          imported.colorProfile === 'p3' &&
          imported.geo === 'ip' &&
          !imported.geoAllow,
        'import',
      )
      await act('more')
      await act('edit')
      await tab(3)
      verify($(field('webglMode')).value === 'warp' && $(field('colorProfile')).value === 'p3', 'graphics edit')
      const savedPreview = preview()
      await generate()
      await act('undoDraft')
      verify(JSON.stringify(preview()) === JSON.stringify(savedPreview), 'undo draft')
      const changed = await generate()
      await fill('colorProfile', 'hdr10')
      await save()
      verify((await rpc('state')).profiles[0].colorProfile === 'hdr10', 'HDR save')
      const updated = (await rpc('state')).profiles[0]
      savedAs(updated, changed)
      verify(updated.history.length === 2 && updated.history[1].seed === imported.seed, 'history persisted')
      await act('more')
      await act('history')
      verify((await wait('.popup')).innerText.includes(changed['MAC 地址']), 'history visible')
      await act('cancel')
      verify(
        document.title.includes('Proxy Browser') &&
          $('.brand').innerText.includes('Proxy Browser') &&
          $('.brand img')?.naturalWidth > 0,
        'brand',
      )
      await act('monitor')
      verify((await wait('.popup')).innerText.includes('检测 DNS'), 'network settings')
      await fill('healthInterval', '15')
      await click('.popup button[type=submit]')
      verify((await rpc('state')).networkOptions.interval === 15, 'health setting')
      await act('network')
      verify((await wait('.popup')).innerText.includes('上次成功记录'), 'network detail')
      await act('cancel')
      await act('about')
      verify((await wait('.popup')).innerText.includes('0.21'), 'about')
      verify(
        $('.popup').innerText.includes('Chromix 内核维护') && $('.popup').innerText.includes('内核更新提醒'),
        'engine maintenance',
      )
      await act('cancel')
      await click('[data-nav=proxy]')
      for (const [id, title] of [
        ['xray', '检查官方版本'],
        ['imports', '批量导入代理'],
        ['subscriptions', 'HTTPS 订阅地址'],
      ]) {
        await act(id)
        verify((await wait('.popup')).innerText.includes(title), id)
        await act('cancel')
      }
      await act('connect')
      await act('result')
      verify($('.popup').innerText.includes('节点连通性'), 'result')
      await act('cancel')
      await click('[data-nav=env]')
      await click('.folders .fui-NavItem')
      verify(document.querySelectorAll('tbody tr').length === 2, 'group filter')
      await click('[data-nav=env]')
      verify(document.querySelectorAll('tbody tr').length === 5, 'group reset')
      await act('new')
      await fill('template', first.id)
      await tab(1)
      verify($(field('proxy')).value.includes('跟随系统'), 'template network')
      verify(
        $(field('rtcMode')).value === 'relay' && $(field('portAllow')).value === '3000,8080',
        'template network privacy',
      )
      await tab(3)
      await expand('canvas')
      verify($(field('canvasMode')).value === 'block' && $(field('webGPU')).value === 'off', 'template privacy')

      await tab(0)
      await act('daily')
      await tab(1)
      verify($(field('rtcMode')).value === 'tcp' && !$(field('portAllow')).value, 'network reset')
      await tab(3)
      verify($(field('canvasMode')).value !== 'block' && $(field('webGPU')).value === '', 'reset')

      if ($('[data-a=useFp]')) await act('useFp')
      if ($(field('screen'))) {
        await fill('screen', '1920x1080')
        await fill('ram', '16')
        verify(!$(field('varyFonts')).checked && $('.summary').innerText.includes('16 GiB'), 'advanced form')
      }
      await act('cancel')
      await rpc('add', {
        items: [
          ['项目文档', '协同办公', '资料'],
          ['开发者中心', '产品研发', '开发'],
          ['个人工作区', '协同办公', '日常,常用'],
        ].map(([name, group, tags], i) => ({
          name,
          group,
          tags,
          engine: i ? 'Chrome' : 'Edge',
          network: 'system',
          blockDevices: true,
          blockXR: true,
          restrictRtc: true,
        })),
      })
      await click('[aria-label="刷新列表"]')
      await wait('tbody tr:nth-child(8)')
      verify(!violations.size, 'CSP ' + [...violations].join(','))
      sessionStorage.preview = '1'
      location.reload()
      return
    }
    if (testView !== 'empty') {
      await wait('tbody tr:nth-child(8)')
      if (testView === 'batch' || testView === 'assign') {
        await act('bulk')
        await act('many')
        await act('numbered')
        await click('form button[type=submit]')
        await wait('.plan')
        verify(document.querySelectorAll('.plan tbody tr').length === 5, 'preview rows')
        const route = $('.plan select')
        route.value = (await rpc('state')).nodes[0].id
        route.dispatchEvent(new Event('change', { bubbles: true }))
        await pause(120)
        verify($('.plan tbody tr').innerText.includes('已分配'), 'row node')
        if(testView==='assign'){
          await save()
          const final=await rpc('state')
          const bound=final.profiles.find(p=>p.name==='环境-001')
          const system=final.profiles.find(p=>p.name==='环境-002')
          verify(final.profiles.length===13 && bound.proxy===final.nodes[0].id && bound.requireProxy && bound.verifyRoute, 'persist individual assignment')
          verify(!system.proxy && !system.requireProxy && system.network==='system','other row unchanged')
        }
      } else if (testView === 'templates') {
        await act('new')
        await fill('template', 'private')
        await expand('templates')
        await fill('templateName', '隐私测试')
        await act('saveTemplate')
        for (let i = 0; i < 50 && !(await rpc('state')).templates.length; i++) await pause(70)
        const entry = (await rpc('state')).templates[0]
        verify(entry.skipNetwork && entry.geo === 'block', 'private saved')
        await fill('template', 'dev')
        await fill('template', entry.id)
        await tab(1)
        verify($(field('portGuard')).checked && $(field('skipNetwork')).checked, 'custom template')
        await click('[data-reset="启动检测"]')
        verify(!$(field('skipNetwork')).checked, 'individual reset')
        await tab(0)
        await click(field('proxy'))
        await fill('proxy', '本地测试')
        const id = (await rpc('state')).nodes[0].id
        await click('[data-route="' + id + '"]')
        verify($(field('requireProxy')).checked, 'selected node locked')
        const draft = preview()
        await generate()
        await act('undoDraft')
        verify(draft['指纹编号'] === preview()['指纹编号'], 'new undo draft')
        await click('.summary [data-jump="位置"]')
        await wait('[aria-label="位置模式"]')
      } else if (['compact', 'editor', 'privacy', 'hardware', 'location'].includes(testView)) {
        await act('new')
        await fill('name', '工作台兼容性测试')
        await fill('group', '产品研发')
        if (testView === 'editor') await generate()
        if (testView !== 'editor' && testView !== 'compact') {
          await expand('meta')
          await fill('tags', '测试,桌面端')
        }
        if (['privacy', 'hardware', 'location'].includes(testView)) {
          await tab(3)
          if ($('[data-a=useFp]')) await act('useFp')
          if ($(field('screen'))) {
            await tab(1)
            verify(
              $(field('lang')).value === 'ip' && $(field('timezone')).value === 'ip',
              'CMX locale defaults',
            )
            await fill('lang', 'fr-FR')
            verify($(field('timezone')).value === 'ip', 'independent locale')
            await fill('lang', 'ip')
            await tab(3)
            await expand('canvas')
            verify(
              !$(field('webglMode')).value &&
                !$(field('varyFonts')).checked &&
                $(field('colorProfile')).value === 'srgb',
              'new CMX defaults',
            )
            if (testView === 'location') {
              await tab(1)
              verify($('[data-a="geo-ip"]').getAttribute('aria-selected') === 'true', 'IP location default')
              verify(!$('[name=latitude]') && $('input[value=ask]').checked, 'ask default')
              await click('input[value=allow]')
              await act('geo-block')
              verify(!$('input[value=allow]'), 'block permission')
              await act('geo-custom')
              verify($('input[value=ask]').checked && $(field('accuracy')).value === '1000', 'custom defaults')
              await fill('latitude', '35.681236')
              await fill('longitude', '139.767125')
              await click('input[value=allow]')
              await save()
              const saved = (await rpc('state')).profiles[0]
              verify(
                saved.geo === 'custom' &&
                  saved.geoAllow &&
                  saved.latitude === '35.681236' &&
                  saved.accuracy === '1000',
                'save coordinates',
              )
              await act('more')
              await act('edit')
              await tab(1)
              verify(
                $('input[value=allow]').checked && $(field('longitude')).value === '139.767125',
                'reload coordinates',
              )
            }
            if (testView === 'hardware') {
              const list = (await rpc('state')).gpuModels
              verify(list.length > 1, 'compatible hardware')
              await fill('webglMode', 'hardware')
              await fill('gpuModel', list[1].name)
              verify($(field('noGL')).disabled && $(field('strictGL')).disabled, '3D control conflict')

              verify($(field('acceleration')).disabled, 'disable GPU conflict')
              await save()
              const created = (await rpc('state')).profiles[0]
              verify(
                created.gpuModel === list[1].name &&
                  !created.warp &&
                  created.ipLang &&
                  created.ipZone &&
                  created.lang === 'fr-FR',
                'saved hardware and locale fallback',
              )
              await act('more')
              await act('copy')
              await tab(3)
              verify($(field('gpuModel')).value === list[1].name, 'copy hardware')
              await fill('webglMode', 'warp')
              verify(!$(field('gpuModel')), 'clear hardware')
              await act('cancel')
              await act('more')
              await act('edit')
              await tab(3)
              verify(
                $(field('webglMode')).value === 'hardware' && $(field('gpuModel')).value === list[1].name,
                'edit hardware',
              )
            }
            if (testView === 'privacy') {
              await fill('cpu', 'native')
              await fill('ram', 'native')
              await expand('local')
              await fill('localName', 'TEST-LAPTOP')
              await fill('localMac', '02-aa-bb-33-44-55')
              verify(
                preview()['设备名称'] === 'TEST-LAPTOP' && preview()['MAC 地址'] === '02-AA-BB-33-44-55',
                'manual records',
              )

              await fill('acceleration', 'on')
              await save()
              const saved = (await rpc('state')).profiles[0]
              verify(
                saved.cpu === 'native' &&
                  saved.ram === 'native' &&
                  saved.deviceName === 'TEST-LAPTOP' &&
                  saved.mac === '02-AA-BB-33-44-55' &&
                  saved.preferGPU,
                'persist 0.21 settings',
              )
              await act('more')
              await act('edit')
              await tab(3)
              await expand('local')
              await expand('canvas')
              verify($(field('localName')).value === 'TEST-LAPTOP', 'manual record restored')
              await fill('canvasMode', 'frames')
              await tab(1)
              await fill('portAllow', '3000, 8080')
              $(field('portAllow')).scrollIntoView({ block: 'center' })
            }
          }
        }
      } else if (testView === 'proxy') await click('[data-nav=proxy]')
      else if (testView === 'monitor') await act('monitor')
      else if (testView === 'about') await act('about')
    }
    await pause(400)
    verify(!violations.size, 'CSP ' + [...violations].join(','))
    await rpc('group', { name: 'UI-PASS' })
  } catch (e) {
    await rpc('group', { name: ('ERR ' + e.message).slice(0, 30).replace(/\s/g, ' ') }).catch(() => {})
    document.title = 'Islet-ERROR ' + e.message
    document.body.innerText = e.message + '\n' + e.stack + '\n' + [...violations].join(',')
  }
})()
