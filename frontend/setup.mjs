export function setupOptions(db) {
  const chromix = db.choices.find((c) => c.key === db.fpKey)
  const testing = db.choices.find((c) => c.key.startsWith('CFT '))
  const xray = db.corePath && /^Xray [0-9]/.test(db.core)
  return [
    {
      id: 'chromix', name: 'Chromix', installed: chromix?.version,
      detail: '第三方固定版 · ' + db.fpKey.split(' ')[1] + ' · 约 207 MB',
    },
    {
      id: 'xray', name: 'Xray-core', installed: xray ? db.core.slice(5) : '',
      detail: db.corePath && !xray ? '本地校验失败，请重新安装' : '用于环境独立代理，直连或跟随系统可跳过',
    },
    {
      id: 'testing', name: 'Chrome for Testing', installed: testing?.version,
      detail: 'Google 独立测试版 · 约 210 MB',
    },
  ]
}

export async function installSelected(db, selected, rpc, report) {
  const pending = setupOptions(db).filter((item) => !item.installed && selected.includes(item.id))
  const failures = {}
  for (const [index, item] of pending.entries()) {
    report(item, index + 1, pending.length)
    try {
      if (item.id === 'xray') {
        const { version } = await rpc('xrayLatest')
        await rpc('xrayInstall', { key: version })
      } else {
        const id = item.id === 'chromix' ? db.fpKey : (await rpc('catalog')).version
        await rpc('install', { id })
      }
    } catch (e) {
      failures[item.id] = e.message
    }
  }
  return failures
}
