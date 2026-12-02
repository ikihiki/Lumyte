import { readFile } from "node:fs/promises";
import { sanitizeReport, REPORT_BYTES } from "./sanitize.mjs";
try {
    const value = await readFile(process.argv[2]);
    if (value.length > REPORT_BYTES) throw Error("cap");
    const report = sanitizeReport(value.toString("utf8"));
    if (report.status !== "parsed" || report.samples !== 5 || report.lost !== 0 || report.moduleTotals.reduce((n, row) => n + row.samples, 0) !== 5) throw Error("format");
    console.log(JSON.stringify({ status: "synthetic-format-verified", fabricatedSamples: 5, actualProcessSamples: false }));
} catch {
    console.log(JSON.stringify({ status: "synthetic-format-incompatible", actualProcessSamples: false }));
    process.exitCode = 78;
}
