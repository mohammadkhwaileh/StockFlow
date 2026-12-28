import { build } from "esbuild-wasm";
import { mkdir, copyFile, readFile, writeFile } from "node:fs/promises";
import postcss from "postcss";
import tailwind from "tailwindcss";
import { parseTemplate } from "@angular/compiler";
const out = "../Api/wwwroot";
await mkdir(out, { recursive: true });
const html = await readFile("app.html", "utf8");
const errors = parseTemplate(html, "app.html").errors;
if (errors?.length) throw Error(errors.join("\n"));
await build({
  entryPoints: ["main.ts"],
  outfile: out + "/main.js",
  bundle: true,
  format: "esm",
  minify: true,
  legalComments: "eof",
  loader: { ".html": "text" },
  tsconfigRaw: { compilerOptions: { experimentalDecorators: true } },
});
const css = await readFile("style.css", "utf8");
const result = await postcss([
  tailwind({ content: ["./app.html"], corePlugins: { preflight: false } }),
]).process(css, { from: "style.css" });
await writeFile(out + "/style.css", result.css);
await copyFile("index.html", out + "/index.html");
for (const f of ["dm-sans", "fraunces", "manrope"]) {
  await copyFile(
    "node_modules/@fontsource-variable/" + f + "/files/" + f + "-latin-wght-normal.woff2",
    out + "/" + f + ".woff2",
  );
  await copyFile("node_modules/@fontsource-variable/" + f + "/LICENSE", out + "/" + f + "-LICENSE.txt");
}

if (process.cwd().includes("Stayora")) await copyFile("jordan.png", out + "/jordan.png");
