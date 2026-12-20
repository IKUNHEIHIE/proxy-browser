# 第三方组件说明

项目的 Apache-2.0 许可适用于本项目原创内容。第三方组件各自的版权和许可继续有效。

## 仓库中的前端资源

- [React 和 React DOM](https://github.com/facebook/react)、[Fluent UI React](https://github.com/microsoft/fluentui) 和 [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) 使用 MIT 许可。Fluent 图标的许可副本见 [scripts/fluent-icons-LICENSE.txt](scripts/fluent-icons-LICENSE.txt)。
- [scripts/bundle.mjs](scripts/bundle.mjs) 收集实际进入各个包的依赖名称、版本和许可文本，并将其保存在 [src/app.js](src/app.js) 和 [src/inspect.html](src/inspect.html)。重新分发时请保留这些声明。完整依赖版本见 [package-lock.json](package-lock.json)。
- 区域和时区目录由 [scripts/locale-catalog.mjs](scripts/locale-catalog.mjs) 使用 ICU 和 IANA 时区数据生成，快照见 [src/LocaleCatalog.cs](src/LocaleCatalog.cs)。

## 构建及测试工具

- esbuild 用于打包前端。可选的图标生成脚本使用 @resvg/resvg-js 2.6.2。
- @fingerprintjs/fingerprintjs 4.6.2 的包元数据标注 BUSL-1.1。它只用于可选的本地对照测试，不嵌入应用，也不随仓库分发其库文件。执行该测试前请阅读[对应版本许可](https://github.com/fingerprintjs/fingerprintjs/blob/v4.6.2/LICENSE)。

## 独立软件

本仓库不分发 Chrome、Edge、[Chrome for Testing](https://googlechromelabs.github.io/chrome-for-testing/)、[Chromix](https://github.com/xiaozhou26/Chromix) 或 [Xray-core](https://github.com/XTLS/Xray-core) 的可执行文件。用户可自行安装或通过工作台从上游获取受支持的版本。各软件适用其上游许可及条款。
