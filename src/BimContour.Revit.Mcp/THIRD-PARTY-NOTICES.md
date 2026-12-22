# Third-party notices — BimContour.Revit.Mcp

The bridge protocol, the command set and the command dispatcher in this module are a port of
[**mcp-servers-for-revit**](https://github.com/Stone-BIM/mcp-servers-for-revit), the Stone-BIM fork of
[mcp-servers-for-revit/revit-mcp](https://github.com/mcp-servers-for-revit/revit-mcp). Both are
distributed under the MIT License. The port keeps the MCP tool names and behaviour of the original
command set; the plugin shell (host integration, ribbon button, settings, window) is BimContour code.

The command kernel in `Ported/`, the embedded MCP tool catalogue (`Bridge/ported-tools.json`) and the
tool profiles (`Bridge/ported-profiles.json`) are a port of
[**KenLP/RevitMCPServer**](https://github.com/KenLP/RevitMCPServer), distributed under the MIT License
below. Its dispatcher, transaction policy, dry-run rollback, approval tokens, read-back verification,
side-effect report, audit log, dialog policy and command-pack contract are kept; the Revit-API
compatibility for Revit 2022/2023 and the integration with the BimContour host are BimContour changes.

## MIT License

Copyright (c) mcp-servers-for-revit contributors

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute,
sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES
OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## KenLP/RevitMCPServer — MIT License

Copyright (c) 2026 Le Phu

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES
OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Changes made by the port

- The Revit side is embedded into the single BimContour add-in (host, DI, ribbon group «Основное», WPF
  window, `settings.json` in `C:\Users\Public\Documents\BimContour\Mcp`) instead of a separate
  `revit_mcp_plugin` add-in.
- The JSON-RPC dispatcher, the native confirmation gate and the read-only policy were rewritten as
  plain C# services (no `RevitMCPSDK` NuGet dependency) and the bridge binds `127.0.0.1` only.
- `send_code_to_revit` (runtime C# compilation) is not ported: BimContour's own `send_code` compiles in the
  stdio server process and sends only the resulting bytes to Revit, gated by an explicit opt-in setting and
  a confirmation on every run.
- The stdio MCP server (`BimContour.Revit.Mcp.Server`) is a small `net48` implementation of the
  MCP `initialize`/`tools/list`/`tools/call` surface instead of the Node.js server.
- The KenLP command kernel is compiled for all supported Revit years (2022-2027): `ElementId.Value`
  and `Category.BuiltInCategory` are replaced by version-neutral accessors, `Document.GetUnusedElements`
  is guarded to Revit 2024+, and the `ParameterFilterRuleFactory` string overload falls back to the
  Revit 2022 case-sensitivity overload. Default interface members are expanded per command because
  .NET Framework 4.8 does not support them.
- Its MCP server's Node.js tool layer is replaced by the embedded catalogue and the C# stdio
  server; its tool profiles are read by the stdio server from `BIMCONTOUR_MCP_PROFILE` (the upstream
  `REVIT_MCP_PROFILE` name is accepted too). Configuration files live in `BimContour\Mcp\` instead of
  the Revit add-ins folder.
- The command-pack loader is adapted to .NET Framework: packs load with `Assembly.LoadFrom` and an
  `AppDomain.AssemblyResolve` dependency resolver (no `AssemblyLoadContext`). Pack commands are
  reachable through `invoke_command`, matching the upstream HTTP-only surface, and require a Release
  module identity.
- The AutoAudit WebView2 panel and the Node.js launcher/client installer are not part of this port;
  the BimContour installer and window own installation and diagnostics.
