// yarn dev: monta o Rasante, abre e fica de olho nos arquivos. Salvou, ele monta e abre de novo. Ctrl+C fecha.
// yarn start: abre o que já está montado, sem ficar no terminal.
import { spawn } from "node:child_process"
import { existsSync, watch } from "node:fs"
import { dirname, join } from "node:path"
import { fileURLToPath } from "node:url"

const project = dirname(fileURLToPath(import.meta.url))
const isWindows = process.platform === "win32"
const once = process.argv.includes("--once")
// Tempo de um "salvar tudo" do editor terminar.
const calm = 400

/** O código de saída, ou null se o programa não existe. */
function run(command, args = [], quiet = false) {
  return new Promise((resolve) => {
    let said = ""
    const child = spawn(command, args, { cwd: project, stdio: quiet ? ["ignore", "pipe", "pipe"] : "inherit" })
    child.stdout?.on("data", (part) => (said += part))
    child.stderr?.on("data", (part) => (said += part))
    child.on("error", () => resolve({ code: null, said }))
    child.on("close", (code) => resolve({ code, said }))
  })
}

const ready = join("dist", process.arch === "arm64" ? "windows-arm" : "windows", "Rasante.exe")

const mac = {
  sources: ["Sources", "Package.swift", "icon"],
  app: join("dist", "Rasante.app"),
  build: () => run("./build-app.sh", [], true),
  // Pelo open, e não direto daqui: assim as permissões são do Rasante, e não do terminal.
  open: () => run("open", [join(project, mac.app)]),
  close: () => run("pkill", ["-x", "Rasante"], true),
  isOpen: async () => (await run("pgrep", ["-x", "Rasante"], true)).code === 0,
}

const windows = {
  sources: ["windows"],
  app: ready,
  // Sem o .NET instalado, abre a versão que já veio montada.
  build: async () => {
    const result = await run("dotnet", ["build", join("windows", "Rasante.App"), "-c", "Release", "-o", join("dist", "dev"), "-v", "quiet", "--nologo"], true)
    windows.app = result.code === null ? ready : join("dist", "dev", "Rasante.exe")
    return result.code === null && existsSync(join(project, ready)) ? { code: 0, said: "" } : result
  },
  open: async () => {
    spawn(join(project, windows.app), [], { cwd: project, detached: true, stdio: "ignore" }).unref()
    return { code: 0 }
  },
  close: () => run("taskkill", ["/IM", "Rasante.exe", "/F"], true),
  isOpen: async () => (await run("tasklist", ["/FI", "IMAGENAME eq Rasante.exe", "/NH"], true)).said.includes("Rasante.exe"),
}

const system = isWindows ? windows : mac
const wait = (time) => new Promise((resolve) => setTimeout(resolve, time))

async function close() {
  await system.close()
  // Aberto de novo antes de o antigo sair, o macOS só traria o antigo para a frente.
  for (let turn = 0; turn < 50 && (await system.isOpen()); turn++) await wait(100)
}

async function open() {
  await close()
  const { code } = await system.open()
  if (code !== 0) console.log("Não consegui abrir o Rasante.")
  return code === 0
}

/** true se montou e abriu. Com erro, a versão que está aberta continua. */
async function refresh() {
  const start = Date.now()
  console.log("Montando…")
  const { code, said } = await system.build()
  if (code !== 0) {
    const errors = said.split("\n").filter((line) => /\berror\b/i.test(line))
    console.log((errors.length ? [...new Set(errors)].slice(0, 20).join("\n") : said.trim()) || "O programa de montar não foi encontrado.")
    console.log("Não montou. Corrija e salve, que eu tento de novo.")
    return false
  }
  if (!(await open())) return false
  console.log(`Rasante aberto (${((Date.now() - start) / 1000).toFixed(1)} s).`)
  return true
}

if (once && existsSync(join(project, system.app))) process.exit((await open()) ? 0 : 1)
let isRunning = await refresh()
if (once) process.exit(isRunning ? 0 : 1)
console.log("De olho nos arquivos. Ctrl+C fecha.")

let isBusy = false, isStale = false, timer
async function changed() {
  isStale = true
  if (isBusy) return
  isBusy = true
  while (isStale) {
    isStale = false
    isRunning = (await refresh()) || isRunning
  }
  isBusy = false
}
for (const source of system.sources.map((name) => join(project, name)).filter(existsSync)) {
  watch(source, { recursive: true }, (_, name) => {
    if (/(^|[\\/])(bin|obj)([\\/]|$)|\.DS_Store|~$/.test(name ?? "")) return
    clearTimeout(timer)
    timer = setTimeout(changed, calm)
  })
}

for (const signal of ["SIGINT", "SIGTERM"]) {
  process.on(signal, async () => {
    if (isRunning) await system.close()
    process.exit(0)
  })
}
// Quem escolhe Sair no menu do Rasante também terminou aqui.
setInterval(async () => {
  if (isRunning && !isBusy && !(await system.isOpen()) && !isBusy) process.exit(0)
}, 2000)
