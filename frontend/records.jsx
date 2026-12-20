import {
  Table,
  TableHeader,
  TableHeaderCell,
  TableBody,
  TableCell,
  TableRow,
  TableCellLayout,
  Caption1,
  Body1Strong,
  Text,
  Avatar,
  Button,
  Badge,
  Checkbox,
  Tooltip,
  Link,
  Spinner,
  Menu,
  MenuTrigger,
  MenuPopover,
  MenuList,
  MenuItem,
  MenuDivider,
  MenuGroupHeader,
} from '@fluentui/react-components'
import {
  Play20Regular,
  Stop20Regular,
  MoreHorizontal20Regular,
  FolderArrowRight20Regular,
  Delete20Regular,
  ArrowCounterclockwise20Regular,
  WindowNew20Regular,
  Edit20Regular,
  Copy20Regular,
  ShieldTask20Regular,
  Apps20Regular,
  Globe20Regular,
  Desktop20Regular,
  PlugConnected20Regular,
} from '@fluentui/react-icons'
import { tags } from './model.mjs'

const columns = [
  ['环境名称', 'name'],
  ['分组 / 标签', 'group'],
  ['代理 / 出口 IP', ''],
  ['状态', ''],
  ['最近打开', 'last'],
  ['操作', ''],
]
const proxyColumns = [
  ['代理名称', 'name'],
  ['服务器', 'address'],
  ['已绑定', ''],
  ['连通性', ''],
  ['操作', ''],
]
export function Records({
  rows,
  env,
  ids,
  select,
  live,
  nodes,
  refs,
  db,
  show,
  act,
  busy,
  probes,
  testNodes,
  testing,
  sortBy,
  sort,
  reverse,
}) {
  return (
    <Table className={env ? 'profiles' : 'proxies'} size="medium" aria-label={env ? '环境列表' : '代理列表'}>
      <TableHeader>
        <TableRow>
          {env && (
            <TableHeaderCell className="pick">
              <Checkbox
                aria-label="全选本页"
                disabled={!rows.length}
                checked={!ids.length ? false : ids.length === rows.length ? true : 'mixed'}
                onChange={() => select(ids.length === rows.length ? [] : rows.map((p) => p.id))}
              />
            </TableHeaderCell>
          )}
          {(env ? columns : proxyColumns).map(([label, key]) => (
            <TableHeaderCell
              key={label}
              sortable={!!key}
              sortDirection={key && key === sort ? (reverse ? 'descending' : 'ascending') : undefined}
              onClick={key ? () => sortBy(key) : undefined}
            >
              {label}
            </TableHeaderCell>
          ))}
        </TableRow>
      </TableHeader>
      <TableBody>
        {rows.map((p) => {
          const { id, name } = p,
            n = nodes.get(p.proxy),
            run = live(p),
            bad = db.broken.includes(id)
          const r = probes[id] || p.checks?.[0],
            checked = ids.includes(id)
          const ref = refs.get(id) || []
          if (!env)
            return (
              <TableRow key={id}>
                <TableCell>
                  <TableCellLayout
                    media={<Avatar color="blue" icon={<Globe20Regular />} shape="square" />}
                    description={p.kind}
                    truncate
                  >
                    <Body1Strong title={name}>{name}</Body1Strong>
                  </TableCellLayout>
                </TableCell>
                <TableCell>
                  <Text truncate wrap={false} title={p.address}>
                    {p.address}
                  </Text>
                </TableCell>
                <TableCell>
                  <Text title={ref.map((x) => x.name).join('、')}>{ref.length} 个环境</Text>
                </TableCell>
                <TableCell>
                  {!r ? (
                    <Caption1>未测试</Caption1>
                  ) : r.pending ? (
                    <Spinner size="tiny" label="测试中" />
                  ) : (
                    <TableCellLayout description={r.checkedAt?.slice(11, 19)}>
                      <Link
                        data-a="result"
                        className={r.ok ? 'good' : 'danger'}
                        onClick={() => show('result', p)}
                      >
                        {r.ok ? r.ms + ' ms' : '未通过'}
                      </Link>
                    </TableCellLayout>
                  )}
                </TableCell>
                <TableCell>
                  <div className="ops">
                    <Button
                      size="small"
                      data-a="connect"
                      icon={<Play20Regular />}
                      disabled={testing}
                      onClick={() => testNodes([id])}
                    >
                      测试
                    </Button>
                    <Button
                      size="small"
                      disabled={testing}
                      appearance="subtle"
                      onClick={() => show('node', p)}
                    >
                      编辑
                    </Button>
                    <Menu>
                      <MenuTrigger disableButtonEnhancement>
                        <Button
                          size="small"
                          disabled={testing}
                          aria-label={name + ' 的更多操作'}
                          icon={<MoreHorizontal20Regular />}
                          appearance="subtle"
                        />
                      </MenuTrigger>
                      <MenuPopover>
                        <MenuList>
                          <MenuItem icon={<ShieldTask20Regular />} onClick={() => act('check', { id })}>
                            本地校验
                          </MenuItem>
                          <MenuItem
                            className="danger"
                            icon={<Delete20Regular />}
                            onClick={() => show('removeNode', p)}
                          >
                            移除代理
                          </MenuItem>
                        </MenuList>
                      </MenuPopover>
                    </Menu>
                  </div>
                </TableCell>
              </TableRow>
            )
          const job = db.jobs[id]
          const notice = db.notices[id]
          const failed = /失败|异常/.test(notice || '')
          const state = job || (bad ? '代理中断' : run ? '运行中' : failed ? '需检查' : '已关闭')
          const network = db.reports[id], sample = network?.sample, previous = db.exits[id]
          const ip = sample?.v4 || sample?.v6
          const note = network?.changed ? 'IP 变动' : network?.duplicates?.length ? 'IP 重复'
            : network?.historical?.length ? '历史重复' : network?.warning ? '请核对' : ''
          const outlet = ip || (network?.pending ? '检测中…' : sample ? '检测失败'
            : previous ? '上次 '+(previous.v4 || previous.v6) : '网络详情')
          const via = n?.name || (p.network === 'system' ? '跟随系统' : '直连')
          const locale = run && db.locales?.[id]
          const language = locale
            ? locale.lang || '浏览器语言'
            : p.ipLang
              ? '语言随 IP'
              : p.lang || '浏览器语言'
          const zone = locale
            ? locale.timezone || '系统时区'
            : p.ipZone
              ? '时区随 IP'
              : p.timezone || '系统时区'
          const engine =
            p.engine === db.fpKey ? 'Chromix' : p.engine === db.legacyKey ? 'FPC' : p.engine.split(' ')[0]
          return (
            <TableRow key={id} aria-selected={checked} appearance={checked ? 'brand' : 'none'}>
              <TableCell className="pick">
                <Checkbox
                  aria-label={'选择 ' + name}
                  checked={checked}
                  onChange={() => select(checked ? ids.filter((i) => i !== id) : [...ids, id])}
                />
              </TableCell>
              <TableCell>
                <TableCellLayout
                  truncate
                  media={
                    <Avatar
                      name={name}
                      initials={Array.from(name)[0]}
                      color={['blue', 'lavender', 'steel', 'teal', 'cornflower'][p.number % 5]}
                      shape="square"
                      size={36}
                    />
                  }
                  description={
                    <span title={[language, zone, locale?.warning].filter(Boolean).join(' · ')}>
                      {'#' +
                        p.number +
                        '  ·  ' +
                        engine +
                        '  ·  ' +
                        (locale?.warning ? '定位失败' : language)}
                    </span>
                  }
                >
                  <Body1Strong title={name + ' · ' + p.engine + ' · ' + id}>{name}</Body1Strong>
                </TableCellLayout>
              </TableCell>
              <TableCell>
                <div className="groupCell" title={[p.group, p.tags, p.note].filter(Boolean).join(' · ')}>
                  <Text truncate wrap={false}>
                    {p.group || '未分组'}
                  </Text>
                  {p.tags ? (
                    <div className="tags">
                      {tags(p)
                        .slice(0, 2)
                        .map((t, i) => (
                          <Badge key={i} size="small" shape="rounded" appearance="tint" color="brand">
                            {t}
                          </Badge>
                        ))}
                    </div>
                  ) : p.note ? (
                    <Caption1 truncate wrap={false}>
                      {p.note}
                    </Caption1>
                  ) : null}
                </div>
              </TableCell>
              <TableCell>
                <TableCellLayout
                  truncate
                  media={
                    n ? (
                      <PlugConnected20Regular />
                    ) : p.network === 'system' ? (
                      <Desktop20Regular />
                    ) : (
                      <Globe20Regular />
                    )
                  }
                  description={p.trash ? n?.kind :
                    <Link data-a="network" title={network?.warning || outlet} className={note ? 'danger' : ''}
                      onClick={() => show('network',p)}>{note && note+' · '}{outlet}</Link>}
                >
                  <Text title={[via,n?.kind].filter(Boolean).join(" · ")}>{via}</Text>
                </TableCellLayout>
              </TableCell>
              <TableCell>
                <Badge
                  title={notice || state}
                  color={bad || failed ? 'danger' : job ? 'brand' : run ? 'success' : 'informative'}
                  appearance="tint"
                  size="medium"
                >
                  {state}
                </Badge>
              </TableCell>
              <TableCell>
                <Caption1 title={p.last}>{p.last?.slice(5, 16) || '尚未打开'}</Caption1>
              </TableCell>
              <TableCell>
                <div className="ops">
                  {p.trash ? (
                    <Button
                      size="small"
                      icon={<ArrowCounterclockwise20Regular />}
                      onClick={() => act('restore', { id })}
                    >
                      恢复
                    </Button>
                  ) : (
                    <>
                      <Button
                        size="small"
                        className={run ? '' : 'launch'}
                        disabled={busy || !!job}
                        icon={run ? <Stop20Regular /> : <Play20Regular />}
                        data-a={run ? 'close' : 'open'}
                        onClick={() => act(run ? 'close' : 'open', { id })}
                      >
                        {job ? '处理中' : run ? '关闭' : '打开'}
                      </Button>
                      <Menu positioning="below-end">
                        <MenuTrigger disableButtonEnhancement>
                          <Button
                            data-a="more"
                            aria-label={name + ' 的更多操作'}
                            appearance="subtle"
                            size="small"
                            icon={<MoreHorizontal20Regular />}
                          />
                        </MenuTrigger>
                        <MenuPopover>
                          <MenuList>
                            <MenuGroupHeader>环境 #{p.number}</MenuGroupHeader>
                            {run && (
                              <MenuItem className="danger" onClick={() => show('terminate', { ...p, pid: db.pids[id] })}>
                                强制结束进程
                              </MenuItem>
                            )}
                            {!run && (
                              <MenuItem data-a="snapshots" disabled={!!job} icon={<ShieldTask20Regular />}
                                onClick={() => show('snapshots', p)}>
                                备份与恢复
                              </MenuItem>
                            )}
                            {!run && !job && (
                              <>
                                <MenuItem
                                  data-a="edit"
                                  icon={<Edit20Regular />}
                                  onClick={() => show('edit', p)}
                                >
                                  编辑环境
                                </MenuItem>
                                <MenuItem
                                  icon={<ShieldTask20Regular />}
                                  onClick={() => act('inspect', { id })}
                                >
                                  打开内核实测页
                                </MenuItem>
                                <MenuItem icon={<Apps20Regular />} onClick={() => act('extensions', { id })}>
                                  打开扩展页
                                </MenuItem>
                              </>
                            )}
                            <MenuItem icon={<Copy20Regular />} data-a="copy" onClick={() => show('copy', p)}>
                              复制配置为新环境
                            </MenuItem>
                            <MenuItem
                              icon={<FolderArrowRight20Regular />}
                              onClick={() => show('move', { ids: [id], group: p.group })}
                            >
                              移动分组
                            </MenuItem>
                            <MenuItem icon={<WindowNew20Regular />} data-a="history" onClick={() => show('history', p)}>
                              参数历史
                            </MenuItem>
                            <MenuItem icon={<WindowNew20Regular />} onClick={() => show('details', p)}>
                              环境信息
                            </MenuItem>
                            {!run && !job && (
                              <>
                                <MenuDivider />
                                <MenuItem
                                  className="danger"
                                  icon={<Delete20Regular />}
                                  onClick={() => show('trash', { ids: [id] })}
                                >
                                  移入回收站
                                </MenuItem>
                              </>
                            )}
                          </MenuList>
                        </MenuPopover>
                      </Menu>
                    </>
                  )}
                </div>
              </TableCell>
            </TableRow>
          )
        })}
      </TableBody>
    </Table>
  )
}
