#!/usr/bin/env node
/**
 * xaml-pack-uri-lint — гейт против абсолютных pack-URI на сборки плагинов.
 *
 * В Debug-сборке (hot reload, см. Directory.Build.props `_HotReloadableProject`)
 * у плагина-модуля AssemblyName = `BimContour.Revit.<Module>.<DevStamp>`,
 * поэтому ссылка
 *   Source="/BimContour.Revit.<Module>;component/Resources/Icons/x.png"
 * не находит ресурс: Revit падает на XamlParseException/FileNotFoundException.
 * Свои ресурсы — только относительным URI: Source="../Resources/Icons/x.png".
 *
 * Абсолютная pack-URI допустима только для стабильных сборок платформы, которые
 * в Debug не штампуются (см. STABLE_ASSEMBLIES): Host, Abstractions, Platform,
 * HotReload.Core. Ui и Ui.Core теперь штампуются вместе с
 * модулями (они перезагружаются без рестарта) — на них абсолютные URI запрещены.
 *
 * Проверяются src/**\/*.xaml и src/**\/*.cs (в .cs — только содержимое строковых
 * литералов, комментарии не считаются). bin/, obj/, TestResults/ пропускаются.
 *
 * Использование:
 *   node tooling/xaml-pack-uri-lint/xaml-pack-uri-lint.mjs [--root <dir>] [--self-test] [--help]
 *   make lint-xaml
 *
 * Exit code: 0 — нарушений нет; 1 — нарушения; 2 — ошибка запуска.
 */
import {
  existsSync,
  mkdirSync,
  mkdtempSync,
  readdirSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from "node:fs";
import { dirname, extname, join, relative, resolve } from "node:path";
import { tmpdir } from "node:os";
import { fileURLToPath } from "node:url";

// Имена, которые в Debug никогда не получают DevStamp (Directory.Build.props):
// для них абсолютная pack-URI безопасна.
const STABLE_ASSEMBLIES = [
  "BimContour.Revit.Host",
  "BimContour.Revit.Abstractions",
  "BimContour.Revit.Platform",
  "BimContour.Revit.HotReload.Core",
];
const STABLE_SET = new Set(STABLE_ASSEMBLIES.map((name) => name.toLowerCase()));

const SKIP_DIRS = new Set(["bin", "obj", "testresults"]);

// `AssemblyName;component/путь` (возможно с версией: `AssemblyName;v1.0;component/`).
// Наличие `;component/` делает ссылку assembly-qualified — абсолютной или
// относительной, но всё равно привязанной к конкретному имени сборки.
const PACK_REF_RE = /(?<asm>BimContour\.Revit\.[A-Za-z0-9_.]+)(?:;[^;"'\s]+)*;component\//g;

// Символы, из которых состоит URI: расширяем найденный `;component/` до полной
// ссылки для сообщения (в т.ч. префикса pack://application:,,,/).
const URI_CHAR_RE = /^[A-Za-z0-9_.:;,/~%#?&=+@$-]$/;

const HELP = `xaml-pack-uri-lint — гейт против абсолютных pack-URI на сборки плагинов.

Зачем: в Debug-сборке (hot reload) AssemblyName модуля —
BimContour.Revit.<Module>.<DevStamp>, поэтому
  Source="/BimContour.Revit.<Module>;component/Resources/..."
не находит ресурс и роняет Revit (XamlParseException/FileNotFoundException).
Свои ресурсы — только относительными URI: Source="../Resources/Icons/x.png".

Абсолютная pack-URI разрешена только для стабильных сборок платформы:
  ${STABLE_ASSEMBLIES.join(", ")}.

Проверяются src/**/*.xaml и src/**/*.cs (в .cs — только строковые литералы);
bin/, obj/, TestResults/ пропускаются.

Использование:
  node tooling/xaml-pack-uri-lint/xaml-pack-uri-lint.mjs
  node tooling/xaml-pack-uri-lint/xaml-pack-uri-lint.mjs --root <dir>
  node tooling/xaml-pack-uri-lint/xaml-pack-uri-lint.mjs --self-test
  make lint-xaml

Коды выхода: 0 — нарушений нет; 1 — нарушения; 2 — ошибка запуска.`;

/** Путь в стиле repo-relative (прямые слеши) для сообщений. */
function toPosix(path) {
  return path.replace(/\\/g, "/");
}

/** Имена файлов для проверки: .xaml и .cs, кроме bin/obj/TestResults. */
function collectSourceFiles(srcDir, found = []) {
  const entries = readdirSync(srcDir, { withFileTypes: true }).sort((a, b) =>
    a.name.localeCompare(b.name),
  );
  for (const entry of entries) {
    const full = join(srcDir, entry.name);
    if (entry.isDirectory()) {
      if (!SKIP_DIRS.has(entry.name.toLowerCase())) collectSourceFiles(full, found);
    } else if (entry.isFile()) {
      const ext = extname(entry.name).toLowerCase();
      if (ext === ".xaml" || ext === ".cs") found.push(full);
    }
  }
  return found;
}

/** Номера строк: смещение начала каждой строки + бинарный поиск по индексу. */
function lineStarts(text) {
  const starts = [0];
  for (let i = 0; i < text.length; i++) if (text[i] === "\n") starts.push(i + 1);
  return starts;
}

function lineOf(starts, index) {
  let low = 0;
  let high = starts.length - 1;
  while (low < high) {
    const mid = (low + high + 1) >> 1;
    if (starts[mid] <= index) low = mid;
    else high = mid - 1;
  }
  return low + 1;
}

/** Заменяет всё, кроме переводов строк, пробелами: длина текста сохраняется. */
function makeMasker(text) {
  const out = text.split("");
  const maskChar = (index) => {
    const ch = text[index];
    out[index] = ch === "\n" || ch === "\r" ? ch : " ";
  };
  return {
    maskChar,
    maskRange(from, to) {
      for (let i = from; i < to; i++) maskChar(i);
    },
    result: () => out.join(""),
  };
}

/** Маскирует XML-комментарии XAML — ссылка в комментарии не является нарушением. */
function maskXmlComments(text) {
  const masker = makeMasker(text);
  let from = 0;
  for (;;) {
    const open = text.indexOf("<!--", from);
    if (open < 0) break;
    const close = text.indexOf("-->", open + 4);
    const stop = close < 0 ? text.length : close + 3;
    masker.maskRange(open, stop);
    from = stop;
  }
  return masker.result();
}

/**
 * Маскирует в C#-файле всё, кроме содержимого строковых литералов
 * (комментарии, код, сигнатуры) — искать pack-URI имеет смысл только в строках.
 * Разбирает обычные, verbatim (@""), интерполированные ($"") и raw ("""...""")
 * литералы; исходный текст не меняет.
 */
function maskNonStringLiterals(text) {
  const n = text.length;
  const masker = makeMasker(text);
  const maskRange = (from, to) => masker.maskRange(from, to);

  // Возвращает индекс за закрывающей кавычкой литерала, который начинается
  // в quoteStart; prefixStart — начало префиксов $/@.
  function scanString(prefixStart, quoteStart, isVerbatim) {
    let quoteRun = 0;
    while (quoteStart + quoteRun < n && text[quoteStart + quoteRun] === '"') quoteRun++;

    // Raw string literal (C# 11): """ ... """; кавычек внутри меньше, чем открывающих.
    if (quoteRun >= 3) {
      maskRange(prefixStart, quoteStart + quoteRun);
      let i = quoteStart + quoteRun;
      while (i < n) {
        if (text[i] !== '"') {
          i++;
          continue;
        }
        let run = 0;
        while (i + run < n && text[i + run] === '"') run++;
        if (run >= quoteRun) {
          maskRange(i, i + run);
          return i + run;
        }
        i += run;
      }
      return n;
    }

    maskRange(prefixStart, quoteStart + 1);
    let i = quoteStart + 1;
    if (isVerbatim) {
      while (i < n) {
        if (text[i] !== '"') {
          i++;
          continue;
        }
        if (i + 1 < n && text[i + 1] === '"') {
          i += 2; // "" — экранированная кавычка внутри verbatim-строки
          continue;
        }
        maskRange(i, i + 1);
        return i + 1;
      }
      return n;
    }
    while (i < n) {
      const ch = text[i];
      if (ch === "\\") {
        i += 2;
        continue;
      }
      if (ch === '"') {
        maskRange(i, i + 1);
        return i + 1;
      }
      if (ch === "\n") return i; // незакрытая строка: дальше не разбираем
      i++;
    }
    return n;
  }

  let i = 0;
  while (i < n) {
    const ch = text[i];
    const next = i + 1 < n ? text[i + 1] : "";
    // Комментарии: // ... до конца строки, /* ... */
    if (ch === "/" && next === "/") {
      let end = i;
      while (end < n && text[end] !== "\n") end++;
      maskRange(i, end);
      i = end;
      continue;
    }
    if (ch === "/" && next === "*") {
      const close = text.indexOf("*/", i + 2);
      const stop = close < 0 ? n : close + 2;
      maskRange(i, stop);
      i = stop;
      continue;
    }
    // Символьный литерал: 'x', '\n', '\''
    if (ch === "'") {
      let end = i + 1;
      while (end < n && text[end] !== "'" && text[end] !== "\n") {
        if (text[end] === "\\") end++;
        end++;
      }
      const stop = end < n && text[end] === "'" ? end + 1 : end;
      maskRange(i, stop);
      i = stop;
      continue;
    }
    // Строка с префиксами $/@ (@"", $"", @$"", $"...)
    if (ch === "@" || ch === "$") {
      let quote = i;
      while (quote < n && (text[quote] === "@" || text[quote] === "$")) quote++;
      if (quote < n && text[quote] === '"') {
        i = scanString(i, quote, text.slice(i, quote).includes("@"));
        continue;
      }
      i++;
      continue;
    }
    if (ch === '"') {
      i = scanString(i, i, false);
      continue;
    }
    i++;
  }
  return masker.result();
}

/** Расширяет найденный токен до полной URI-строки для сообщения. */
function extractUri(text, start, end) {
  let from = start;
  let to = end;
  while (from > 0 && URI_CHAR_RE.test(text[from - 1])) from--;
  while (to < text.length && URI_CHAR_RE.test(text[to])) to++;
  return text.slice(from, to);
}

/** Абсолютная ссылка на свою сборку или на другую сборку модуля. */
function referenceKind(relPath, assemblyName) {
  const parts = relPath.split("/");
  const project = parts[0] === "src" && parts.length > 1 ? parts[1].toLowerCase() : null;
  return project === assemblyName.toLowerCase() ? "self" : "cross";
}

function violationMessage(violation) {
  if (violation.kind === "self") {
    return (
      `абсолютная pack-URI на собственную сборку «${violation.asm}»: в Debug она называется ` +
      `«${violation.asm}.<DevStamp>», ресурс не найдётся — нужен относительный URI ` +
      `(«../Resources/...»); ссылка: ${violation.uri}`
    );
  }
  return (
    `абсолютная pack-URI на сборку модуля «${violation.asm}»: в Debug имя сборки штампуется ` +
    `(«${violation.asm}.<DevStamp>»), ресурс не найдётся — нужен относительный URI или ` +
    `стабильная сборка платформы; ссылка: ${violation.uri}`
  );
}

/** Сканирует <root>/src и возвращает найденные нарушения. */
function scan(root) {
  const srcDir = join(root, "src");
  const files = collectSourceFiles(srcDir);
  const violations = [];
  let xamlCount = 0;
  let csCount = 0;

  for (const file of files) {
    const relPath = toPosix(relative(root, file));
    const text = readFileSync(file, "utf8");
    const isXaml = extname(file).toLowerCase() === ".xaml";
    const masked = isXaml ? maskXmlComments(text) : maskNonStringLiterals(text);
    const starts = lineStarts(text);
    if (isXaml) xamlCount++;
    else csCount++;

    for (const match of masked.matchAll(PACK_REF_RE)) {
      const asm = match.groups.asm;
      if (STABLE_SET.has(asm.toLowerCase())) continue;
      const start = match.index ?? 0;
      violations.push({
        file: relPath,
        line: lineOf(starts, start),
        asm,
        uri: extractUri(masked, start, start + match[0].length),
        kind: referenceKind(relPath, asm),
      });
    }
  }

  return { fileCount: files.length, xamlCount, csCount, violations };
}

function printResult(result) {
  for (const violation of result.violations) {
    console.log(`${violation.file}:${violation.line}: ${violationMessage(violation)}`);
  }

  const checked = `проверено файлов: ${result.fileCount} (xaml: ${result.xamlCount}, cs: ${result.csCount})`;
  if (result.violations.length > 0) {
    console.log(`\nНарушений: ${result.violations.length}; ${checked}.`);
    console.log(`Абсолютная pack-URI допустима только для стабильных сборок: ${STABLE_ASSEMBLIES.join(", ")}.`);
    console.log("Правило — AGENTS.md, Gotcha «Свои ресурсы XAML — только относительными URI»; гейт — make lint-xaml.");
    return 1;
  }
  console.log(`pack-URI в порядке: ${checked}, нарушений нет.`);
  return 0;
}

/** Самопроверка на синтетических фикстурах во временном каталоге. */
function selfTest() {
  const fixtures = [
    [
      "src/BimContour.Revit.Alpha/Views/Good.xaml",
      [
        '<UserControl x:Class="Demo.Good">',
        '  <Image Source="../Resources/Icons/RibbonIcon16.png" />',
        '  <Image Source="Resources/Icons/RibbonIcon16.png" />',
        '  <ResourceDictionary Source="/BimContour.Revit.Platform;component/Themes/UiResources.xaml" />',
        '  <Image Source="/BimContour.Revit.Host;component/Resources/Icons/TabIcon16.png" />',
        '  <Image Source="/BimContour.Revit.HotReload.Core;component/Resources/x.png" />',
        "  <!-- Было бы нарушением, но это комментарий:",
        '       Source="/BimContour.Revit.Alpha;component/Resources/Icons/x.png" -->',
        "</UserControl>",
      ].join("\n"),
    ],
    [
      "src/BimContour.Revit.Alpha/Views/BadSelf.xaml",
      [
        '<UserControl x:Class="Demo.BadSelf">',
        '  <Image Source="/BimContour.Revit.Alpha;component/Resources/Icons/Bad.png" />',
        "</UserControl>",
      ].join("\n"),
    ],
    [
      "src/BimContour.Revit.Alpha/Views/BadCross.xaml",
      [
        '<UserControl x:Class="Demo.BadCross">',
        '  <Image Source="/BimContour.Revit.Beta;component/Resources/Icons/Bad.png" />',
        "</UserControl>",
      ].join("\n"),
    ],
    [
      "src/BimContour.Revit.Alpha/Views/BadPack.xaml",
      [
        '<UserControl x:Class="Demo.BadPack">',
        '  <ResourceDictionary Source="pack://application:,,,/BimContour.Revit.Alpha.Core;component/Themes/Bad.xaml" />',
        "</UserControl>",
      ].join("\n"),
    ],
    [
      "src/BimContour.Revit.Alpha/Services/UsesUri.cs",
      [
        "namespace Demo;",
        "",
        "internal static class UsesUri",
        "{",
        '    private const string Good = "/BimContour.Revit.Platform;component/Themes/UiResources.xaml";',
        "    // Абсолютная self-ссылка в комментарии — не нарушение:",
        '    // "/BimContour.Revit.Alpha;component/Resources/Icons/InComment.png"',
        '    private const string Bad = "/BimContour.Revit.Alpha;component/Resources/Icons/Bad.png";',
        "}",
      ].join("\n"),
    ],
    [
      "src/BimContour.Revit.Alpha/obj/Generated.xaml",
      '<UserControl Source="/BimContour.Revit.Alpha;component/obj/Bad.png" />',
    ],
    [
      "src/BimContour.Revit.Alpha/bin/Debug/Generated.xaml",
      '<UserControl Source="/BimContour.Revit.Alpha;component/bin/Bad.png" />',
    ],
    [
      "src/BimContour.Revit.Alpha/TestResults/Generated.xaml",
      '<UserControl Source="/BimContour.Revit.Alpha;component/TestResults/Bad.png" />',
    ],
  ];

  const dir = mkdtempSync(join(tmpdir(), "xaml-pack-uri-lint-"));
  const failures = [];
  const check = (ok, label) => {
    console.log(`  ${ok ? "OK  " : "FAIL"} ${label}`);
    if (!ok) failures.push(label);
  };

  try {
    for (const [relPath, content] of fixtures) {
      const full = join(dir, ...relPath.split("/"));
      mkdirSync(dirname(full), { recursive: true });
      writeFileSync(full, content, "utf8");
    }

    console.log(`self-test: временный корень ${dir}`);
    const result = scan(dir);
    const ofFile = (relPath) => result.violations.filter((v) => v.file === relPath);
    const selfBad = ofFile("src/BimContour.Revit.Alpha/Views/BadSelf.xaml");
    const crossBad = ofFile("src/BimContour.Revit.Alpha/Views/BadCross.xaml");
    const packBad = ofFile("src/BimContour.Revit.Alpha/Views/BadPack.xaml");
    const csBad = ofFile("src/BimContour.Revit.Alpha/Services/UsesUri.cs");

    check(result.fileCount === 5, "bin/, obj/ и TestResults/ пропущены (5 файлов из 8)");
    check(result.violations.length === 4, `найдено ровно 4 нарушения (фактически: ${result.violations.length})`);
    check(
      selfBad.length === 1 &&
        selfBad[0].kind === "self" &&
        selfBad[0].asm === "BimContour.Revit.Alpha" &&
        selfBad[0].line === 2,
      "абсолютная self-ссылка в XAML поймана (kind=self, file:line)",
    );
    check(
      crossBad.length === 1 && crossBad[0].kind === "cross" && crossBad[0].asm === "BimContour.Revit.Beta",
      "абсолютная cross-module ссылка поймана (kind=cross)",
    );
    check(
      packBad.length === 1 &&
        packBad[0].asm === "BimContour.Revit.Alpha.Core" &&
        packBad[0].uri.startsWith("pack://application:,,,/"),
      "формат pack://application:,,,/...;component пойман, URI в сообщении полный",
    );
    check(
      csBad.length === 1 && csBad[0].asm === "BimContour.Revit.Alpha" && csBad[0].line === 8,
      "в .cs поймана только строка-константа, комментарий не считается",
    );
    check(
      ofFile("src/BimContour.Revit.Alpha/Views/Good.xaml").length === 0,
      "относительные URI и абсолютные URI стабильных сборок (Platform/Host/HotReload.Core) проходят",
    );
    check(
      !result.violations.some((v) => /\/(bin|obj|TestResults)\//.test(v.file)),
      "нарушения из пропущенных каталогов не репортятся",
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }

  if (failures.length > 0) {
    console.error(`\nself-test: провалено проверок — ${failures.length}.`);
    return 1;
  }
  console.log("\nself-test: все проверки пройдены.");
  return 0;
}

/** Корень репозитория: --root, иначе от расположения скрипта, иначе от cwd. */
function resolveRoot(rootArg) {
  if (rootArg) {
    const explicit = resolve(rootArg);
    if (!existsSync(join(explicit, "src"))) {
      console.error(`не найден каталог src в --root «${explicit}»`);
      return null;
    }
    return explicit;
  }
  const scriptRoot = resolve(dirname(fileURLToPath(import.meta.url)), "..", "..");
  if (existsSync(join(scriptRoot, "src"))) return scriptRoot;
  if (existsSync(join(process.cwd(), "src"))) return process.cwd();
  console.error("не найден каталог src: запускайте из корня репозитория или укажите --root <dir>");
  return null;
}

function main(argv) {
  let rootArg = null;
  let runSelfTest = false;

  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === "--help" || arg === "-h") {
      console.log(HELP);
      return 0;
    }
    if (arg === "--self-test") {
      runSelfTest = true;
      continue;
    }
    if (arg === "--root") {
      rootArg = argv[++i] ?? null;
      if (!rootArg) {
        console.error("--root требует каталог: node xaml-pack-uri-lint.mjs --root <dir>");
        return 2;
      }
      continue;
    }
    if (arg.startsWith("-")) {
      console.error(`неизвестный аргумент «${arg}»; см. --help`);
      return 2;
    }
    if (rootArg) {
      console.error(`лишний аргумент «${arg}»; см. --help`);
      return 2;
    }
    rootArg = arg; // позиционный корень — как у skill-lint
  }

  if (runSelfTest) return selfTest();

  const root = resolveRoot(rootArg);
  if (!root) return 2;
  const result = scan(root);
  return printResult(result);
}

process.exitCode = main(process.argv.slice(2));
