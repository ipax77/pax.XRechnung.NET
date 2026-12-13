// Run after publishing. Pass a Playwright package directory or install playwright locally.
const { chromium } = require(process.argv[2] || "playwright");
const http = require("node:http");
const fs = require("node:fs");
const path = require("node:path");
const assert = require("node:assert/strict");
const root = path.resolve(process.argv[3] || "artifacts/wasm-probe/wwwroot");
const mime = { ".wasm": "application/wasm", ".js": "text/javascript", ".html": "text/html", ".json": "application/json" };
const server = http.createServer((req, res) => {
    const url = new URL(req.url, "http://localhost");
    const file = path.resolve(root, "." + (url.pathname === "/" ? "/index.html" : url.pathname));
    if (!file.startsWith(root + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile())
        return res.writeHead(404).end();
    res.writeHead(200, { "Content-Type": mime[path.extname(file)] || "application/octet-stream" });
    fs.createReadStream(file).pipe(res);
});

async function probe() {
    const browser = await chromium.launch();
    try {
        const context = await browser.newContext();
        const page = await context.newPage();
        page.on("pageerror", console.error);
        page.on("console", msg => { if (msg.type() === "error" || /exception|critical/i.test(msg.text())) console.error(msg.text()); });
        await page.goto("http://127.0.0.1:" + server.address().port);
        await page.locator("button").waitFor();
        await context.setOffline(true);
        const requests = [];
        context.on("request", r => requests.push(r.url()));
        let previous;
        for (const run of ["cold", "repeat"]) {
            const start = Date.now();
            await page.locator("button").click({ timeout: 120000 });
            await page.waitForFunction(() => document.querySelector("#result").textContent.startsWith("{"), null, { timeout: 120000 });
            const report = JSON.parse(await page.locator("#result").textContent());
            console.log(run, report.outputs.length, "cases", Date.now() - start, "ms", requests.length, "requests");
            assert.ok(report.passed, JSON.stringify(report.outputs.filter(x => !x.passed)));
            const findings = report.outputs.map(({ms, ...finding}) => finding);
            if (previous) assert.deepEqual(findings, previous);
            previous = findings;
            assert.deepEqual(requests, []);
        }
    } finally { await browser.close(); }
}

server.listen(0, "127.0.0.1", () => probe().catch(error => {
    console.error(error);
    process.exitCode = 1;
}).finally(() => server.close()));
