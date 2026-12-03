# MioKit.Expression

MioKit 的表达式计算插件。可在搜索框即时计算表达式并回车复制结果，在 Monaco 脚本工作台编写 Lua 自定义函数，也可通过 MioKit Host MCP 调用计算与脚本配置工具。

表达式由 NCalc 解析。Lua 由 MioKit 宿主执行，兼容的 JavaScript 由 ClearScript V8 执行。运行环境需要 MioKit 1.3.2 及随宿主提供的 SDK 1.3.2 或更高版本。[NCalc](https://github.com/ncalc/ncalc)

## 功能

- **搜索框即输即算**：开启「全局搜索直接计算」后，输入 `1+2*3` 实时预览，回车复制；空框可计算剪贴板中的单行表达式
- **命令作用域**：`calc` / `expression` 进入计算作用域（无需开启全局计算）
- **剪贴板参数**：复制 `1,2,3` 后输入 `add`，等价于 `add(1,2,3)`
- **Lua 自定义函数**：返回一张函数表，即可在表达式中按函数名调用
- **脚本工作台**：Monaco 编辑器、脚本检查、函数清单、运行日志与全局设置
- **Host MCP**：计算表达式、查看已加载函数，读取、检查并应用工作台的 Lua 配置
- **结果格式化**：可配置小数精度（0–28）与千分位显示

## 配置说明

可在脚本工作台「全局设置」中调整；「全局搜索直接计算」也可在宿主「插件功能设置 → 配置 → 搜索」中切换，两边共用同一配置。

| 配置 | 默认 | 说明 |
|---|---|---|
| 全局搜索直接计算 | 关 | 开启后，全局搜索框可直接识别并计算表达式；关闭时仍可用 `calc` / `expression` 进入计算作用域 |
| 自定义脚本 | 开 | 控制脚本函数和插件随附的常用函数。关闭后仅使用 NCalc 运算符与内置函数 |
| Lua 自定义脚本 | 开 | 新配置的源码为空。开启后，应用的 Lua 函数可用于计算 |
| JavaScript 兼容 | 新配置默认关 | 升级时沿用原有 JavaScript 配置。后续版本将停止支持 JavaScript 自定义脚本，请尽快迁移到 Lua |
| 千分位分隔符 | 关 | 开启后将 `1000000` 显示为 `1,000,000` |
| 小数精度 | 10 | decimal 保留 0–28 位小数；`0` 表示舍入到整数 |

Lua 与 JavaScript 源码分别保存在插件数据目录的 `settings.json`。在工作台点击「应用更改」保存配置。关闭脚本开关后仍可编辑原有源码。同名的自定义函数优先生效的是 Lua 版本，工作台函数清单会显示来源和生效状态。

## 用法示例

| 输入 | 结果 |
|---|---|
| `1 + 2 * 3` | `7` |
| `10% + 0.2` | `0.3` |
| `sqrt(144)` | `12` |
| `add(1, 2, 3)` | `6`（需开启脚本功能） |

在工作台的 Lua 编辑器中填写以下代码，开启脚本功能并应用更改。搜索框输入 `double(21)`，结果为 `42`。

```lua
return {
  double = function(n)
    return n * 2
  end,
}
```

从 JavaScript 迁移时，将 `window.expression` 上的函数改为 Lua 函数并从表中返回。可先在工作台检查 Lua 源码并试算，再关闭 JavaScript 兼容。以下是同一个函数的旧用法。

```javascript
window.expression = Object.assign(window.expression || {}, {
  double: (n) => n * 2,
});
```

Lua 在检查脚本及每次调用函数时都会重新运行初始化代码。请使用固定的导出函数名。每个函数可返回一个数字、文本、布尔值或 `nil`。

插件随附的常用函数包括 `add`、`multiply`、`avg`、`maximum`、`minimum`、`factorial`、`fib`、`isPrime`、`toBase`、`fromBase`、`roundTo`、`percent`、`random` 和 `randomInt`。

运算符支持算术、比较、逻辑和三元运算。`10%` 按百分比处理，`10 % 3` 按取模处理。[NCalc 语法文档](https://ncalc.github.io/ncalc/articles/index.html)

## 在宿主 Lua 脚本中计算

启用 Expression 插件，并在调用方脚本的权限中开启「调用插件对象」。调用 `expression.calculate` 计算 NCalc 表达式，也可调用工作台当前已启用的 Lua 或 JavaScript 函数。

```lua
local value = expression.calculate("sqrt(144) + 2")
return value * 3  -- 42
```

结果以 Lua 数字、布尔值、字符串或 `nil` 返回。数值可直接参与 Lua 运算。表达式出错时可用 `pcall(expression.calculate, "1+")` 捕获错误。

## Host MCP

在 MioKit「基础设置 → 其他 → AI 设置」开启 Host MCP，使用设置页显示的地址连接。插件启用后，可用 `browse` 搜索 `plugin/miokit.expression/expression` 并用 `describe` 查询方法参数和返回值。[Host MCP 文档](https://github.com/tiny-isle/MioKit.CodeAgent/blob/main/skills/miokit-plugin-core/references/host-mcp.md)

- `call_read` 可调用 `calculate` 进行纯 NCalc 运算，`list_functions` 查询函数，`get_lua_config` 读取已保存的 Lua 配置。
- `call_write` 可调用 `calculate_with_scripts` 执行包含已应用脚本函数的表达式，`check_lua` 检查草稿并运行其初始化代码，`apply_lua_config` 保存和应用 Lua 配置。
- 调用 `apply_lua_config` 时将 `get_lua_config` 返回的 `revision` 作为 `expectedRevision`。遇到修订冲突时先重新读取配置。修订号仅在当前插件运行期间有效。

## 项目结构

```text
plugin/     # 插件源码、vue-ui、plugin.json
preview/    # Avalonia 预览宿主
tests/      # xUnit 测试
pack.ps1    # 打包脚本
```

前端构建产物输出到 `plugin/ui/dist`（不入库，打包时写入 nupkg）。

## 开发

```powershell
cd plugin\vue-ui
pnpm install
pnpm run build

cd ..\..
dotnet restore MioKit.Expression.slnx
dotnet test tests/MioKit.Expression.Tests.csproj -c Release
dotnet build MioKit.Expression.slnx -c Release
```

调试前端时可在 `plugin/vue-ui` 运行 `pnpm run dev`（默认 `http://localhost:5003`）。

打包：

```powershell
.\pack.ps1 -PackageVersion 1.0.1
```

输出：`artifacts/MioKit.Expression.<version>.nupkg`。推送 `v*` 标签（如 `v1.0.1`）后，GitHub Actions 会用同一脚本打包，并把 `.nupkg` 挂到对应 GitHub Release（不自动发布到 NuGet）。
