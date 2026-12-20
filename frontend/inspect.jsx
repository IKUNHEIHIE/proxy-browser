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
      gl = canvas.getContext('webgl2')
      if (!gl) throw Error()
      const results = []
      for (let round=0; round<6; round++) {
        await new Promise(resolve => setTimeout(resolve, 16))
        const start = performance.now()
        for (let i=0;i<32;i++) {
          gl.clearColor(i/32,round/6,0.5,1)
          gl.clear(gl.COLOR_BUFFER_BIT)
        }
        gl.finish()
        if (gl.isContextLost()) throw Error()
        if (round) results.push(performance.now() - start)
      }
      setTiming('WebGL 2 · 32 次清屏耗时中位数 ' + results.sort((a,b)=>a-b)[2].toFixed(2) + ' ms')
    } catch { setTiming('WebGL 2 不可用或测试中断。') }
    finally { gl?.getExtension('WEBGL_lose_context')?.loseContext(); setPending(false) }
  }
  return <Card appearance="outline">
    <Subtitle1>本地诊断</Subtitle1>
    <div className="row">
      <Button data-a="voices" onClick={list}>查看语音列表</Button>
      <Button data-a="benchmark" onClick={benchmark} disabled={pending}>{pending ? '测试中…' : '测试图形性能'}</Button>
    </div>
    <Caption1>仅在点击后读取语音名称和语言，不播放声音。图形测试使用 256 × 256 画布，预热后测量 5 轮，仅供相同条件下比较。</Caption1>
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
            <LocationCheck />
            <LocalDiagnostics />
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
