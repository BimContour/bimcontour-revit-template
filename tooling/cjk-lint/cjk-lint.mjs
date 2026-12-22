#!/usr/bin/env node
/**
 * cjk-lint — гейт против китайских строк в исходниках плагинов.
 *
 * Портированный набор команд MCP-моста пришёл с китайскими сообщениями: они попадали в историю
 * сообщениями: они попадали в историю отмены Revit, в диалоги, в ответы ИИ-агенту и в
 * лог. Все такие строки переведены на ru/en (см. McpText), и гейт не даёт притащить их
 * снова — в том числе следующим портированным куском.
 *
 * Проверяются:
 *   - src/**\/*.cs  — только содержимое строковых литералов (комментарии не считаются,
 *                     китайские комментарии остаются как отдельный долг и не ломают CI);
 *   - src/**\/*.xaml — текст и атрибуты, XML-комментарии не считаются.
 *
 * bin/, obj/, TestResults/ игнорируются.
 *
 * Использование:
 *   node tooling/cjk-lint/cjk-lint.mjs [--root <dir>] [--self-test] [--help]
 *   make lint-cjk
 *
 * Exit code: 0 — нарушений нет; 1 — нарушения; 2 — ошибка запуска.
 */
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join, relative, resolve } from "node:path";
import { tmpdir } from "node:os";
import { fileURLToPath } from "node:url";

const SKIP_DIRS = new Set(["bin", "obj", "testresults"]);

// CJK: иероглифы и кана плюс китайская пунктуация (、。「」). Полноширинные формы
// (＋, ％) сознательно не входят: это обычные глифы интерфейса, а не текст на китайском.
const CJK_RE = /[\u3000-\u303f\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff]/;

/** Номера строк: смещение начала каждой строки. */
function lineStarts(text) {
  const starts = [0];
  for (let i = 0; i < text.length; i++) if (text[i] === "\n") starts.push(i + 1);
  return starts;
}

function lineAndColumn(starts, index) {
  let low = 0;
  let high = starts.length - 1;
  while (low < high) {
    const mid = (low + high + 1) >> 1;
    if (starts[mid] <= index) low = mid;
    else high = mid - 1;
  }
  return { line: low + 1, column: index - starts[low] + 1 };
}

/**
 * Собирает смещения символов CJK внутри строковых литералов C#-файла.
 * Комментарии, символьные литералы и код не считаются; в интерполированных строках
 * разбираются вложенные выражения (и их собственные строки), поэтому `{a + "б"}` не
 * обрывает литерал на первой кавычке.
 */
function cjkInStringLiterals(text) {
  const hits = [];
  const n = text.length;

  const markString = (from, to) => {
    for (let i = from; i < to; i++) if (CJK_RE.test(text[i])) hits.push(i);
  };

  const skipLineComment = (from) => {
    let i = from;
    while (i < n && text[i] !== "\n") i++;
    return i;
  };

  const skipBlockComment = (from) => {
    const close = text.indexOf("*/", from + 2);
    return close < 0 ? n : close + 2;
  };

  const skipCharLiteral = (from) => {
    let i = from + 1;
    while (i < n && text[i] !== "'" && text[i] !== "\n") {
      if (text[i] === "\\") i++;
      i++;
    }
    return i < n && text[i] === "'" ? i + 1 : i;
  };

  // Выражение внутри { }: возвращает индекс за закрывающей скобкой.
  const skipInterpolation = (from) => {
    let depth = 1;
    let i = from;
    while (i < n) {
      const ch = text[i];
      const next = i + 1 < n ? text[i + 1] : "";
      if (ch === "/" && next === "/") {
        i = skipLineComment(i);
        continue;
      }
      if (ch === "/" && next === "*") {
        i = skipBlockComment(i);
        continue;
      }
      if (ch === "'") {
        i = skipCharLiteral(i);
        continue;
      }
      if (ch === "$" || ch === "@" || ch === '"') {
        const advanced = skipStringAt(i);
        if (advanced > i) {
          i = advanced;
          continue;
        }
      }
      if (ch === "{") depth++;
      if (ch === "}") {
        depth--;
        if (depth === 0) return i + 1;
      }
      i++;
    }
    return n;
  };

  // Строковый литерал, начинающийся с префиксов $/@ в позиции from.
  // Возвращает индекс за закрывающей кавычкой; 0 — если это не литерал.
  const skipStringAt = (from) => {
    let quote = from;
    while (quote < n && (text[quote] === "@" || text[quote] === "$")) quote++;
    if (quote >= n || text[quote] !== '"') return 0;

    const prefix = text.slice(from, quote);
    const verbatim = prefix.includes("@");
    const interpolated = prefix.includes("$");

    // Raw string literal (C# 11): """ ... """
    let quoteRun = 0;
    while (quote + quoteRun < n && text[quote + quoteRun] === '"') quoteRun++;
    if (quoteRun >= 3) {
      let i = quote + quoteRun;
      while (i < n) {
        if (text[i] !== '"') {
          if (CJK_RE.test(text[i])) hits.push(i);
          i++;
          continue;
        }
        let run = 0;
        while (i + run < n && text[i + run] === '"') run++;
        if (run >= quoteRun) return i + run;
        markString(i, i + run);
        i += run;
      }
      return n;
    }

    let i = quote + 1;
    let contentEnd = i;

    while (i < n) {
      const ch = text[i];
      if (verbatim && ch === '"' && i + 1 < n && text[i + 1] === '"') {
        // "" в verbatim-строке — экранированная кавычка, литерал продолжается.
        markString(contentEnd, i);
        i += 2;
        contentEnd = i;
        continue;
      }
      if (!verbatim && ch === "\\") {
        // \x — экранирование; CJK-символов в escape-последовательностях нет.
        i += 2;
        continue;
      }
      if (interpolated && ch === "{" && i + 1 < n && text[i + 1] === "{") {
        markString(contentEnd, i);
        i += 2;
        contentEnd = i;
        continue;
      }
      if (interpolated && ch === "}" && i + 1 < n && text[i + 1] === "}") {
        markString(contentEnd, i);
        i += 2;
        contentEnd = i;
        continue;
      }
      if (interpolated && ch === "{") {
        markString(contentEnd, i);
        i = skipInterpolation(i + 1);
        contentEnd = i;
        continue;
      }
      if (ch === '"') {
        markString(contentEnd, i);
        return i + 1;
      }
      if (!verbatim && ch === "\n") {
        // Незакрытая строка: до конца строки считаем литералом, дальше не разбираем.
        markString(contentEnd, i);
        return i;
      }
      i++;
    }

    markString(contentEnd, n);
    return n;
  };

  let i = 0;
  while (i < n) {
    const ch = text[i];
    const next = i + 1 < n ? text[i + 1] : "";
    if (ch === "/" && next === "/") {
      i = skipLineComment(i);
      continue;
    }
    if (ch === "/" && next === "*") {
      i = skipBlockComment(i);
      continue;
    }
    if (ch === "'") {
      i = skipCharLiteral(i);
      continue;
    }
    if (ch === "$" || ch === "@" || ch === '"') {
      const advanced = skipStringAt(i);
      if (advanced > i) {
        i = advanced;
        continue;
      }
    }
    i++;
  }

  return hits;
}

/** Смещения CJK в XAML вне XML-комментариев. */
function cjkInXaml(text) {
  const hits = [];
  let i = 0;
  while (i < text.length) {
    const open = text.indexOf("<!--", i);
    const scanTo = open < 0 ? text.length : open;
    for (let k = i; k < scanTo; k++) if (CJK_RE.test(text[k])) hits.push(k);
    if (open < 0) break;
    const close = text.indexOf("-->", open + 4);
    i = close < 0 ? text.length : close + 3;
  }
  return hits;
}

function collectFiles(dir, found = []) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) {
      if (SKIP_DIRS.has(entry.name.toLowerCase())) continue;
      collectFiles(full, found);
      continue;
    }
    if (entry.isFile() && (entry.name.endsWith(".cs") || entry.name.endsWith(".xaml"))) found.push(full);
  }
  return found;
}

function scan(root) {
  const files = collectFiles(root);
  const violations = [];

  for (const file of files) {
    const text = readFileSync(file, "utf8");
    const hits = file.endsWith(".cs") ? cjkInStringLiterals(text) : cjkInXaml(text);
    if (hits.length === 0) continue;

    const starts = lineStarts(text);
    const lines = new Map();
    for (const index of hits) {
      const { line, column } = lineAndColumn(starts, index);
      if (!lines.has(line)) lines.set(line, column);
    }

    const fileLines = text.split("\n");
    for (const [line, column] of lines) {
      const content = fileLines[line - 1]?.trim() ?? "";
      violations.push({
        file: relative(root, file).split("\\").join("/"),
        line,
        column,
        text: content.length > 120 ? content.slice(0, 120) + "…" : content,
      });
    }
  }

  violations.sort((left, right) => left.file.localeCompare(right.file) || left.line - right.line);
  return violations;
}

function printResult(violations) {
  if (violations.length === 0) {
    console.log("cjk-lint: китайских строк в src нет.");
    return;
  }

  console.log(`cjk-lint: ${violations.length} строк(и) с китайским текстом — переведите на ru/en:`);
  for (const violation of violations) {
    console.log(`  ${violation.file}:${violation.line}:${violation.column}: ${violation.text}`);
  }
  console.log("");
  console.log("Где текст видит пользователь или ИИ-агент, используйте McpText.Say/Format (ru/en);");
  console.log("комментарии не проверяются — их долг закрывается отдельно.");
}

function selfTest() {
  const dir = mkdtempSync(join(tmpdir(), "cjk-lint-"));
  try {
    mkdirSync(join(dir, "src"), { recursive: true });

    writeFileSync(
      join(dir, "src", "HasCjk.cs"),
      [
        "// 中文注释 — не считается",
        "internal static class A",
        "{",
        '    public const string Ok = "Привет";',
        '    public const string Bad = "获取元素";',
        '    public static readonly string Inline = $"x {1} 元素";',
        '    public static readonly string Nested = $"{string.Join(\", \", 1)} 元素";',
        "}",
      ].join("\n"),
      "utf8",
    );

    writeFileSync(
      join(dir, "src", "Clean.cs"),
      ['internal static class B', "{", '    public const string Ok = "Ошибка";', "}"].join("\n"),
      "utf8",
    );

    writeFileSync(
      join(dir, "src", "HasCjk.xaml"),
      ['<Window><!-- 注释 -->', '    <TextBlock Text="Элементы" />', '    <TextBlock Text="元素" />', "</Window>"].join("\n"),
      "utf8",
    );

    writeFileSync(join(dir, "src", "Clean.xaml"), '<Window><TextBlock Text="Элементы" /></Window>', "utf8");

    // Строка перед хвостовым комментарием: комментарий не должен прятать литерал.
    writeFileSync(
      join(dir, "src", "WithTrailingComment.cs"),
      'public const string No = "获取"; // комментарий не считается',
      "utf8",
    );

    const violations = scan(join(dir, "src"));
    const expected = [
      { file: "HasCjk.cs", line: 5 },
      { file: "HasCjk.cs", line: 6 },
      { file: "HasCjk.cs", line: 7 },
      { file: "HasCjk.xaml", line: 3 },
      { file: "WithTrailingComment.cs", line: 1 },
    ];

    if (violations.length !== expected.length) {
      console.error("cjk-lint self-test: ожидалось", expected.length, "нарушений, найдено", violations.length);
      printResult(violations);
      return false;
    }

    for (let i = 0; i < expected.length; i++) {
      if (violations[i].file !== expected[i].file || violations[i].line !== expected[i].line) {
        console.error("cjk-lint self-test: не совпало", violations[i], expected[i]);
        return false;
      }
    }

    console.log("cjk-lint self-test: ok");
    return true;
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

function resolveRoot(rootArg) {
  if (!rootArg) {
    return resolve(fileURLToPath(new URL("../..", import.meta.url)), "src");
  }
  return resolve(rootArg);
}

function main(argv) {
  let rootArg = null;
  let runSelfTest = false;

  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === "--root") {
      rootArg = argv[++i];
      continue;
    }
    if (argv[i] === "--self-test") {
      runSelfTest = true;
      continue;
    }
    if (argv[i] === "--help" || argv[i] === "-h") {
      console.log("cjk-lint: node tooling/cjk-lint/cjk-lint.mjs [--root <dir>] [--self-test]");
      return 0;
    }
    console.error(`cjk-lint: неизвестный аргумент ${argv[i]}`);
    return 2;
  }

  if (runSelfTest) return selfTest() ? 0 : 1;

  const root = resolveRoot(rootArg);
  if (!existsSync(root)) {
    console.error(`cjk-lint: каталог не найден: ${root}`);
    return 2;
  }

  const violations = scan(root);
  printResult(violations);
  return violations.length === 0 ? 0 : 1;
}

process.exitCode = main(process.argv.slice(2));
