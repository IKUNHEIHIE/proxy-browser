import { build } from 'esbuild'
import { readFileSync, writeFileSync, readdirSync } from 'node:fs'
import { dirname } from 'node:path'

async function bundle(entry) {
  const result = await build({
    entryPoints: [entry],
    bundle: true,
    loader: { '.svg': 'dataurl' },
    jsx: 'automatic',
    target: 'chrome115',
    format: 'iife',
    platform: 'browser',
    define: { 'process.env.NODE_ENV': '"production"' },
    minify: true,
    legalComments: 'inline',
    metafile: true,
    write: false,
  })
  // Retain notices from packages actually shipped in the embedded resource.
  const packages = new Set()
  for (const file of Object.keys(result.metafile.outputs).flatMap((out) =>
    Object.keys(result.metafile.outputs[out].inputs),
  )) {
    if (!file.includes('node_modules/')) continue
    let dir = dirname(file)
    while (dir !== '.') {
      try {
        const pkg = JSON.parse(readFileSync(dir + '/package.json', 'utf8'))
        if (pkg.name) {
          packages.add(dir)
          break
        }
      } catch (e) {
        if (e.code !== 'ENOENT') throw e
      }
      dir = dirname(dir)
    }
  }
  const notices = new Map()
  for (const dir of [...packages].sort()) {
    const pkg = JSON.parse(readFileSync(dir + '/package.json', 'utf8'))
    const files = readdirSync(dir)
      .filter((x) => /^(license|licence|notice)(\.(txt|md))?$/i.test(x))
      .map((x) => dir + '/' + x)
    if (!files.length && pkg.name === '@fluentui/react-icons') files.push('scripts/fluent-icons-LICENSE.txt')
    if (!files.length) throw Error('Missing license: ' + dir)
    const license = files.map((f) => readFileSync(f, 'utf8').trim()).join('\n')
    if (!notices.has(license)) notices.set(license, [])
    notices.get(license).push(pkg.name + ' ' + pkg.version)
  }
  const text = [...notices].map(([l, n]) => n.join(', ') + '\n\n' + l).join('\n\n')
  console.log('Bundled ' + packages.size + ' packages for ' + entry)
  return result.outputFiles[0].text + '\n/*!\n' + text.replaceAll('*/', '* /') + '\n*/\n'
}
const main = await bundle('frontend/main.jsx')
const report = await bundle('frontend/inspect.jsx')
const template = readFileSync('frontend/inspect.template.html', 'utf8')
  .replace('__BRAND_ICON__','data:image/svg+xml;base64,'+readFileSync('assets/proxy-browser.svg').toString('base64'))
  .replace('/* GPU_PROBE */', () => readFileSync('frontend/gpu.mjs','utf8').replace(/^export /gm,''))
writeFileSync('src/app.js', main)
writeFileSync(
  'src/inspect.html',
  template.replace('/* REPORT_UI */', () => report.replace(/<\/script/gi, '<\\/script')),
)
