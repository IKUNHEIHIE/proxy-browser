// Optional asset rebuild. Requires @resvg/resvg-js 2.6.2. Run from the project root.
const fs = require('node:fs')
const { Resvg } = require('@resvg/resvg-js')
const src = fs.readFileSync('assets/proxy-browser.svg')
const render = width => {
  const image = new Resvg(src, {fitTo:{mode:'width', value:width}}).render()
  if(image.width!==width || image.height!==width)throw new Error('Invalid raster size')
  return image.asPng()
}
const sizes = [16,20,24,28,32,40,48,64,96,128,256]
const header = Buffer.alloc(6+16*sizes.length)
header.writeUInt16LE(1,2)
header.writeUInt16LE(sizes.length,4)
let offset = header.length
const images = sizes.map((size,index) => {
  const image = render(size)
  const row = 6+16*index
  header[row] = header[row+1] = size % 256
  header.writeUInt16LE(1,row+4)
  header.writeUInt16LE(32,row+6)
  header.writeUInt32LE(image.length,row+8)
  header.writeUInt32LE(offset,row+12)
  offset += image.length
  return image
})
fs.writeFileSync('assets/proxy-browser.ico',Buffer.concat([header,...images]))
fs.writeFileSync('assets/proxy-browser.png',render(512))
