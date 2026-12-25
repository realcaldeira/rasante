import assert from "node:assert/strict"
import { spawn } from "node:child_process"
import { chmodSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import test from "node:test"

/** Um projeto de mentira, com o macOS de mentira: cada programa anota que foi chamado. */
function pretend() {
  const root = mkdtempSync(join(tmpdir(), "rasante-dev-")), tools = join(root, "bin"), log = join(root, "log"), alive = join(root, "alive")
  for (const folder of [tools, join(root, "Sources"), join(root, "dist", "Rasante.app")]) mkdirSync(folder, { recursive: true })
  copyFileSync(new URL("dev.mjs", import.meta.url), join(root, "dev.mjs"))
  writeFileSync(log, "")
  const script = (path, text) => { writeFileSync(path, `#!/bin/sh\n${text}\n`); chmodSync(path, 0o755) }
  script(join(root, "build-app.sh"), `echo monta >> '${log}'\nif grep -q quebrado Sources/a.swift; then echo 'a.swift:1:1: error: quebrado'; exit 1; fi`)
  script(join(tools, "open"), `echo "abre $1" >> '${log}'; touch '${alive}'`)
  script(join(tools, "pkill"), `echo fecha >> '${log}'; mv '${alive}' '${alive}.antes' 2>/dev/null; true`)
  script(join(tools, "pgrep"), `test -e '${alive}'`)
  writeFileSync(join(root, "Sources", "a.swift"), "bom")
  const child = (...args) => {
    const started = spawn(process.execPath, [join(root, "dev.mjs"), ...args], { env: { ...process.env, PATH: `${tools}:/usr/bin:/bin` } })
    started.said = ""
    started.stdout.on("data", (part) => (started.said += part))
    started.ended = new Promise((resolve) => started.on("close", resolve))
    return started
  }
  return { root, alive, child, steps: () => readFileSync(log, "utf8").trim().split("\n").map((line) => line.split(" ")[0]) }
}

async function until(isTrue, what) {
  for (let turn = 0; turn < 400; turn++) {
    if (isTrue()) return
    await new Promise((resolve) => setTimeout(resolve, 20))
  }
  assert.fail(what)
}

const onMac = { skip: process.platform !== "darwin" }

test("yarn dev monta, abre, remonta ao salvar e fecha com Ctrl+C", onMac, async () => {
  const fake = pretend(), dev = fake.child()
  await until(() => dev.said.includes("De olho nos arquivos"), "não abriu")
  assert.deepEqual(fake.steps(), ["monta", "fecha", "abre"])

  writeFileSync(join(fake.root, "Sources", "a.swift"), "quebrado")
  await until(() => dev.said.includes("Não montou"), "não avisou do erro")
  assert.match(dev.said, /a\.swift:1:1: error: quebrado/)
  assert.ok(existsSync(fake.alive), "com erro, a versão aberta continua")

  writeFileSync(join(fake.root, "Sources", "a.swift"), "bom de novo")
  await until(() => dev.said.split("Rasante aberto").length === 3, "não abriu a versão nova")

  dev.kill("SIGINT")
  assert.equal(await dev.ended, 0)
  assert.ok(!existsSync(fake.alive))
})

test("yarn start só abre o que já está montado", onMac, async () => {
  const fake = pretend(), start = fake.child("--once")
  assert.equal(await start.ended, 0)
  assert.deepEqual(fake.steps(), ["fecha", "abre"])
})
