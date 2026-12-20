import { useEffect, useState } from 'react'
import {
  Badge, Body1Strong, Button, Caption1, Checkbox, Dialog, DialogActions, DialogBody,
  DialogContent, DialogSurface, DialogTitle, MessageBar, MessageBarBody, Spinner, Text,
} from '@fluentui/react-components'
import { ArrowDownload20Regular, CheckmarkCircle20Filled } from '@fluentui/react-icons'
import brandIcon from '../assets/proxy-browser.svg'
import { setupOptions, installSelected } from './setup.mjs'

export function Setup({ db, run, busy, error, rpc, refresh, finish }) {
  const options = setupOptions(db)
  const [selected, setSelected] = useState(() => options
    .filter((item) => !item.installed && item.id !== 'testing').map((item) => item.id))
  const [current, setCurrent] = useState(null)
  const [progress, setProgress] = useState('')
  const [failures, setFailures] = useState({})
  const browsers = db.choices.filter((c) => !c.pinned || c.key.startsWith('CFT '))
  const count = options.filter((item) => !item.installed && selected.includes(item.id)).length
  const failed = Object.keys(failures).length > 0
  useEffect(() => {
    if (!current) return
    let active = true
    const timer = setInterval(async () => {
      try {
        const result = await rpc(current.id === 'xray' ? 'xrayProgress' : 'progress')
        if (active && result.progress) setProgress(result.progress)
      } catch { /* The installation request reports errors. */ }
    }, 700)
    return () => { active = false; clearInterval(timer) }
  }, [current, rpc])

  function start() {
    run(async () => {
      setFailures({})
      const errors = await installSelected(db, selected, rpc, (item, index, total) => {
        setProgress('')
        setCurrent({ ...item, index, total })
      })
      setCurrent(null)
      if (!Object.keys(errors).length) return finish(true)
      setFailures(errors)
      setSelected(Object.keys(errors))
      await refresh()
    })
  }

  return (
    <Dialog open onOpenChange={(_, d) => {
      if (!d.open && !busy && d.type === 'escapeKeyDown') run(finish)
    }}>
      <DialogSurface className="popup setup" data-dialog="setup">
        <DialogBody>
          <DialogTitle>
            <span className="line">
              <img src={brandIcon} width="42" height="42" alt="" />
              {db.setupNeeded ? '欢迎使用 Proxy Browser' : '初始化向导'}
            </span>
          </DialogTitle>
          <DialogContent className="popupBody">
            <div className="setupHost">
              <div className="line">
                <CheckmarkCircle20Filled />
                <Body1Strong>工作台已就绪</Body1Strong>
              </div>
              <Caption1>{browsers.map((c) => c.title + ' ' + c.version).join('　·　')}</Caption1>
            </div>
            <Text>可以直接使用已有浏览器，也可以按需安装以下组件。</Text>
            <div className="setupList">
              {options.map((item) => (
                <div key={item.id} className="setupItem">
                  <div className="between">
                    <Checkbox name={item.id} label={item.name} disabled={busy || !!item.installed}
                      checked={!!item.installed || selected.includes(item.id)}
                      onChange={(_, d) => setSelected((prev) => d.checked
                        ? [...prev, item.id] : prev.filter((id) => id !== item.id))} />
                    {item.installed && <Badge appearance="tint" color="success">已安装 · {item.installed}</Badge>}
                    {current?.id === item.id && <Spinner size="tiny" />}
                  </div>
                  <Caption1>{item.detail}</Caption1>
                  {failures[item.id] && <MessageBar intent="error">
                    <MessageBarBody>{failures[item.id]}</MessageBarBody>
                  </MessageBar>}
                </div>
              ))}
            </div>
            {current ? (
              <Text role="status">{current.index} / {current.total}　{current.name} · {progress || '正在准备安装…'}</Text>
            ) : (
              <Caption1>点击安装后通过本机网络从 GitHub 或 Google 下载。固定版浏览器不会自动更新，建议仅用于可信站点测试。可在「版本与数据」重新打开向导。</Caption1>
            )}
            {error && <MessageBar intent="error"><MessageBarBody>{error}</MessageBarBody></MessageBar>}
          </DialogContent>
          <DialogActions fluid>
            {count > 0 && <Button data-a="skipSetup" disabled={busy} onClick={() => run(finish)}>
              {failed ? '先进入工作台' : '稍后安装'}
            </Button>}
            <Button appearance="primary" disabled={busy} data-a="startSetup"
              icon={count ? <ArrowDownload20Regular /> : null}
              onClick={() => count ? start() : run(finish)}>
              {current ? '正在安装' : !count ? '进入工作台' : failed ? '重试所选组件' : '一键安装并开始'}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  )
}
