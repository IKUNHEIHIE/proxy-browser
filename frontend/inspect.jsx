import brandIcon from '../assets/proxy-browser.svg'
import { Fragment, useState } from 'react'
import { createRoot } from 'react-dom/client'
import {
  FluentProvider,
  Button,
  Card,
  Title1,
  Subtitle1,
  Text,
  Caption1,
  Spinner,
  Badge,
  Table,
  TableBody,
  TableCell,
  TableHeader,
  TableHeaderCell,
  TableRow,
} from '@fluentui/react-components'
import { ArrowSync20Regular } from '@fluentui/react-icons'
import { theme } from './theme.mjs'
import { canvasModes, rtcModes } from './model.mjs'
import { baselineKey, observations, parseBaseline, changes } from './baseline.mjs'

function Rendering({ diagnostics: d }) {
  const warning = [d.path, d.background].some(x => x !== '硬件渲染迹象')
  return <Card appearance="outline">
    <div className="row">
      <Subtitle1>图形与字体</Subtitle1>
      <Badge appearance="tint" color={warning ? 'informative' : 'success'}>页面 · {d.path}</Badge>
    </div>
    <dl>
      <dt>图形配置</dt><dd>{d.mode}</dd>
      <dt>WebGL 实测</dt><dd>页面 · {d.path}　/　Worker · {d.background}</dd>
      <dt>WebGPU {d.webgpuOff ? '限制' : '实测'}</dt><dd>页面 · {d.gpuPage || '未确认'}　/　Worker · {d.gpuWorker || '未确认'}</dd>
      <dt>字体配置</dt><dd>{d.fontMode}</dd>
      <dt>文字宽度实测</dt><dd>{!d.fontDiff ? '两端数据不完整' : d.fontDiff.length
        ? '测量不同的字体有 ' + d.fontDiff.join('、') : '页面与 Worker 的 9 组样本文字宽度相同'}</dd>
    </dl>
    <Caption1>路径依据 WebGL 1 和 2 公开的渲染器名称推断。型号设置可能影响读数，不能据此确认实际 GPU 负载。文字宽度会受字体回退影响，不能用来清点已安装字体。</Caption1>
  </Card>
}

function Privacy({ diagnostics: d }) {
  const expected = d.rtc === 'off' ? '不可用' : ['relay','udp'].includes(d.rtc) ? '仅中继' : '可创建'
  return <Card appearance="outline">
    <Subtitle1>Canvas 与 WebRTC</Subtitle1>
    <dl>
      <dt>Canvas 策略</dt><dd>{canvasModes[d.canvasMode] || '未指定'}</dd>
      <dt>本地端口保护</dt><dd>{d.guard?'已配置 · 本页不探测本地服务':'未配置'}</dd>
      <dt>纯色像素偏差</dt><dd>{d.solid}</dd>
      <dt>读取 / 重画差异</dt><dd>{d.repeated ? d.repeated + ' 像素（各 10 次最大值）' : '无法比较'}</dd>
      <dt>WebRTC 策略</dt><dd>{rtcModes[d.rtc] || '未指定'} · {d.connection}{d.rtc && expected !== d.connection && ' · 请核对策略'}</dd>
    </dl>
    <Caption1>纯色样本仅衡量本页像素，稳定的扰动也可能有偏差。本地连接检查不发送探测包，不验证代理路由或通话质量。</Caption1>
  </Card>
}
function Baseline({ rows }) {
  function read() {
    try { return { saved: parseBaseline(localStorage.getItem(baselineKey)) } }
    catch { return { error: '无法读取本地基准。请检查存储权限，或清除损坏的记录。' } }
  }
  const [{ saved, error }, setState] = useState(read)
  const current = observations(rows)
  const diff = saved ? changes(saved.values, current) : []
  function save(clear) {
    try {
      if (clear) localStorage.removeItem(baselineKey)
      else {
        const code = crypto.randomUUID().slice(0, 8).toUpperCase()
        localStorage.setItem(baselineKey, JSON.stringify({ code, time: Date.now(), values: current }))
      }
      setState(read())
    } catch { setState({ saved, error: '无法更新本地基准，请检查浏览器存储权限。' }) }
  }
  return <Card appearance="outline" data-a="baseline">
    <div className="row">
      <Subtitle1>重启对照与本地存储</Subtitle1>
      <div className="tools">
        <Button data-a="saveBaseline" onClick={() => save(false)}>{saved ? '更新基准' : '保存本次基准'}</Button>
        {(saved || error) && <Button data-a="clearBaseline" onClick={() => save(true)}>清除基准</Button>}
      </div>
    </div>
    <Text role="status" data-baseline-code={saved?.code}>{error || (saved
      ? '基准 ' + saved.code + ' · ' + new Date(saved.time).toLocaleString() +
        (diff.length ? ' · ' + diff.length + ' 项读数变化' : ' · 可比较的读数没有变化')
      : '当前页面尚未保存基准。保存后，重启同一环境并再次打开实测页即可对照。')}</Text>
    {diff.length > 0 && <div className="tableWrap">
      <Table className="comparison" aria-label="与已保存基准的差异">
        <TableHeader><TableRow>{['检测项', '已保存', '本次'].map(x =>
          <TableHeaderCell key={x}>{x}</TableHeaderCell>)}</TableRow></TableHeader>
        <TableBody>{diff.map(([name, from, to]) =>
          <TableRow key={name}><TableCell>{name}</TableCell><TableCell>{from}</TableCell><TableCell>{to}</TableCell></TableRow>)}</TableBody>
      </Table>
    </div>}
    <Caption1>仅在点击保存后，将图形、字体、Canvas、音频、屏幕、处理器、内存及语言时区读数和随机编号写入此页的 localStorage。基准只保留一份，不上传。系统更新和设置变化也可能改变读数。</Caption1>
    <Caption1>在另一个独立环境打开此页，不应看到相同的基准编号。如出现相同编号，请检查是否复制、恢复或共用了资料目录。此检查仅覆盖当前本地页面的存储，不代表所有网站数据均已隔离。</Caption1>
  </Card>
}

const root = createRoot(document.getElementById('root'))
function LocationCheck() {
  const [result, setResult] = useState('')
  const [pending, setPending] = useState(false)
  function read() {
    const finish = (text) => {
      setResult(text)
      setPending(false)
    }
    if (!navigator.geolocation) return finish('当前页面无法使用位置服务。')
    setPending(true)
    setResult('正在等待位置权限或定位结果…')
    try {
      navigator.geolocation.getCurrentPosition(
        ({ coords }) =>
          finish(
            '纬度 ' + coords.latitude + ' · 经度 ' + coords.longitude + ' · 精度 ' + coords.accuracy + ' 米',
          ),
        (e) => finish(e.code === 1 ? '位置权限已拒绝' : e.code === 3 ? '定位超时' : '位置不可用'),
        { maximumAge: 0, timeout: 8000 },
      )
    } catch {
      finish('位置不可用')
    }
  }
  return (
    <Card appearance="outline">
      <div className="row">
        <Subtitle1>网页位置</Subtitle1>
        <Button onClick={read} disabled={pending}>
          读取位置
        </Button>
      </div>
      <Caption1>
        点击后才会请求位置。浏览器默认模式可能使用系统定位并显示真实坐标。结果仅在此页显示。
      </Caption1>
      {result && <Text role="status">{result}</Text>}
    </Card>
  )
}
function LocalDiagnostics() {
  const [voices, setVoices] = useState(null)
  const [timing, setTiming] = useState('')
  const [pending, setPending] = useState(false)
  async function list() {
    const synth = window.speechSynthesis
    if (!synth) return setVoices('当前内核未提供语音列表。')
    try {
      if (!synth.getVoices().length) await new Promise(resolve => {
        const done = () => { clearTimeout(timer); synth.removeEventListener('voiceschanged', done); resolve() }
        const timer = setTimeout(done, 1500)
        synth.addEventListener('voiceschanged', done)
      })
      const all = synth.getVoices()
      setVoices(all.length ? all.map(v => v.name + ' · ' + v.lang + (v.localService ? ' · 本地' : '')) : '尚未读取到语音，可稍后再试。')
    } catch { setVoices('语音列表不可用。') }
  }
  async function benchmark() {
    setPending(true)
    let gl
    try {
      const canvas = document.createElement('canvas')
      canvas.width = canvas.height = 256
      gl = canvas.getContext('webgl2', { antialias: false })
      if (!gl) throw Error()
      const results = []
      const buffer = new Uint8Array(256 * 256 * 4)
      gl.enable(gl.SCISSOR_TEST)
      for (let round=0; round<6; round++) {
        await new Promise(resolve => setTimeout(resolve, 16))
        const start = performance.now()
        for (let i=0;i<64;i++) {
          gl.scissor((i % 8) * 32, Math.floor(i / 8) * 32, 32, 32)
          gl.clearColor(i/64,round/6,0.5,1)
          gl.clear(gl.COLOR_BUFFER_BIT)
        }
        // Read back once so deferred clears are included. Discard the pixels.
        gl.readPixels(0, 0, 256, 256, gl.RGBA, gl.UNSIGNED_BYTE, buffer)
        const elapsed = performance.now() - start
        if (gl.isContextLost() || gl.getError() !== gl.NO_ERROR) throw Error()
        if (round) results.push(elapsed)
      }
      const median = results.sort((a,b)=>a-b)[2]
      setTiming('WebGL 2 · 绘制与读回耗时中位数 ' + (median < 0.005 ? '低于计时精度' : median.toFixed(2) + ' ms'))
    } catch { setTiming('WebGL 2 不可用、读回受限或测试中断。') }
    finally { gl?.getExtension('WEBGL_lose_context')?.loseContext(); setPending(false) }
  }
  return <Card appearance="outline">
    <Subtitle1>本地诊断</Subtitle1>
    <div className="row">
      <Button data-a="voices" onClick={list}>查看语音列表</Button>
      <Button data-a="benchmark" onClick={benchmark} disabled={pending}>{pending ? '测试中…' : '测试图形性能'}</Button>
    </div>
    <Caption1>仅在点击后读取语音名称和语言，不播放声音。图形测试在 256 × 256 画布上绘制 64 个色块并读回，预热后测量 5 轮。结果包含数据传输时间，仅供相同条件下比较。</Caption1>
    {timing && <Text role="status" data-timing>{timing}</Text>}
    {voices && (Array.isArray(voices) ? <details open><summary>网页可见的语音 · {voices.length} 项</summary>
      <ul>{voices.map((v,i)=><li key={i}>{v}</li>)}</ul></details> : <Text>{voices}</Text>)}
  </Card>
}
window.renderReport = (report, onReady) =>
  root.render(
    <FluentProvider theme={theme} className="report" lang="zh-CN">
      <main>
        <header>
          <div className="brand">
            <img src={brandIcon} width="38" height="38" alt="" />
            <Subtitle1>Proxy Browser</Subtitle1>
          </div>
          <Button appearance="primary" icon={<ArrowSync20Regular />} onClick={() => location.reload()}>
            重新检测
          </Button>
        </header>
        <Title1 as="h1">浏览器内核实测</Title1>
        <Text>直接调用页面与后台线程的浏览器接口。自动检测在本机运行，不请求位置。</Text>
        {!report ? (
          <Spinner label="检测中…" />
        ) : (
          <Fragment>
            <Card appearance="outline">
              <div className="row">
                <Subtitle1>兼容性检查</Subtitle1>
                <Badge appearance="tint" color={report.issues.length ? 'warning' : 'success'}>
                  {report.issues.length ? report.issues.length + ' 项提示' : '未发现差异'}
                </Badge>
              </div>
              {report.issues.map((item) => (
                <Text key={item}>{item}</Text>
              ))}
              <Caption1>
                以下计数只反映明确配置的项目。兼容性提示单独列出。本页不采集 HTTP 请求头，也不判定匿名性。
              </Caption1>
            </Card>
            <Rendering diagnostics={report.diagnostics} />
            <Privacy diagnostics={report.diagnostics} />
            <LocalDiagnostics />
            <Baseline rows={report.rows} />
            <LocationCheck />
            <Card appearance="outline">
              <div className="row">
                <Subtitle1>隐私与显示设置</Subtitle1>
                <Badge
                  size="large"
                  appearance="tint"
                  id="verdict"
                  color={
                    report.fail || report.issues.length
                      ? 'warning'
                      : !report.total
                        ? 'informative'
                        : 'success'
                  }
                >
                  {report.total
                    ? report.total -
                      report.fail +
                      ' / ' +
                      report.total +
                      ' 项符合设置' +
                      (report.issues.length ? ' · 另有提示' : '')
                    : '未指定对照项'}
                </Badge>
              </div>
              <div className="tableWrap">
                <Table aria-label="页面与后台线程实测结果">
                  <TableHeader>
                    <TableRow>
                      {['检测项', '配置预期', '当前页面', '后台线程 · Worker', '对照结果'].map((x) => (
                        <TableHeaderCell key={x}>{x}</TableHeaderCell>
                      ))}
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {report.rows.map(({ title, expected, left, right, cls, status }) => (
                      <TableRow key={title}>
                        <TableCell>{title}</TableCell>
                        <TableCell>{String(expected ?? '—')}</TableCell>
                        <TableCell>{String(left)}</TableCell>
                        <TableCell>{String(right ?? '—')}</TableCell>
                        <TableCell>
                          <Badge
                            className={cls}
                            color={cls === 'ok' ? 'success' : cls === 'fail' ? 'warning' : 'informative'}
                            appearance="tint"
                          >
                            {status}
                          </Badge>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            </Card>
            <Caption1>
              仅对照环境中明确开启的限制与指定值。“符合”表示本次读数符合预期。接口本身不可用也可能产生相同结果。横线表示未检测。“两端不同”提示页面与
              Worker 的测量存在差异。自定义型号会核对 WebGL 名称、WebGPU 厂商、架构及设备可用性。WebGPU
              未公开具体型号时，无法确认两个接口指向同一型号。
            </Caption1>
            <Card appearance="outline">
              <div className="row">
                <Subtitle1>网页可见信息</Subtitle1>
                <Caption1>来自当前窗口</Caption1>
              </div>
              <Text>
                逻辑处理器数量、屏幕尺寸等是浏览器报告的特征。不同环境仍可能显示相同的值。这里不读取硬件序列号，也不判定网站能否关联访问。
              </Text>
              <dl
                ref={(node) => {
                  if (node) onReady()
                }}
              >
                {report.facts.map(([k, v]) => (
                  <Fragment key={k}>
                    <dt>{k}</dt>
                    <dd>{v}</dd>
                  </Fragment>
                ))}
              </dl>
            </Card>
            <Caption1>
              摘要用于比较相同测试在不同环境和重启前后的输出。摘要相同不代表设备相同，变化也不证明匿名性。音频测试仅离线渲染，不播放声音。此页不探测代理出口。
            </Caption1>
          </Fragment>
        )}
      </main>
    </FluentProvider>,
  )
window.renderReport()
