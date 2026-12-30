import { existsSync } from "node:fs";
import { readFile, writeFile } from "node:fs/promises";
import { dirname, isAbsolute, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const [file, prefix] = process.argv.slice(2);
if (!file || !prefix) {
  console.error("Usage: prefix-lcov.mjs <lcov.info> <repo-relative-prefix>");
  process.exit(1);
}

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const normalized = prefix.replace(/\\/g, "/").replace(/\/$/, "");
const packageDir = resolve(repoRoot, normalized);
const text = await readFile(file, "utf8");
const rewritten = text.replace(/^SF:(.*)$/gm, (_, source) => `SF:${toRepoRelative(source.trim())}`);
await writeFile(file, rewritten);

function toRepoRelative(source) {
  const path = source.replace(/\\/g, "/");
  const candidates = [];
  if (isAbsolute(path)) {
    candidates.push(path);
  } else {
    candidates.push(resolve(repoRoot, path));
    candidates.push(resolve(packageDir, path));
  }

  for (const absolute of candidates) {
    if (!existsSync(absolute)) continue;
    const repoRelative = relative(repoRoot, absolute).replace(/\\/g, "/");
    if (repoRelative && !repoRelative.startsWith("..")) return repoRelative;
  }

  const joined = path.startsWith(normalized + "/") || path === normalized
    ? path
    : `${normalized}/${path.replace(/^\.\//, "")}`;
  return collapse(joined);
}

function collapse(path) {
  const parts = [];
  for (const part of path.split("/")) {
    if (!part || part === ".") continue;
    if (part === "..") parts.pop();
    else parts.push(part);
  }
  return parts.join("/");
}
