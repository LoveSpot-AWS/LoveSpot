// Báo cáo độ phủ test của Lovespot.Business, gộp unit test và integration test, theo module (thư mục).
// Chạy từ thư mục gốc repo:
//   dotnet test backend --collect "XPlat Code Coverage" --results-directory <thư mục> -- \
//     DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include="[Lovespot.Business]*"
//   node scripts/coverage-business.js <thư mục> > docs/coverage-business.md
// Một dòng tính là đã phủ nếu bất kỳ bộ test nào chạy qua; nhánh lấy số nhánh đã phủ lớn nhất giữa các bộ.
const fs = require("fs"), path = require("path");

const dir = process.argv[2];
if (!dir) {
  console.error("Cách dùng: node scripts/coverage-business.js <thư mục kết quả coverage>");
  process.exit(1);
}

function find(d, out = []) {
  for (const e of fs.readdirSync(d, { withFileTypes: true })) {
    const p = path.join(d, e.name);
    if (e.isDirectory()) find(p, out); else if (e.name === "coverage.cobertura.xml") out.push(p);
  }
  return out;
}

// file -> line -> { hits, covered, total }
const files = new Map();
const reports = find(dir);
for (const report of reports) {
  const xml = fs.readFileSync(report, "utf8");
  for (const cls of xml.matchAll(/<class [^>]*filename="([^"]+)"[^>]*>([\s\S]*?)<\/class>/g)) {
    const file = cls[1].replace(/\\/g, "/");
    // Code sinh tự động khi build (thư mục obj/, ví dụ source generator của Regex) không phải code nghiệp vụ.
    if (file.split("/").includes("obj")) continue;
    if (!files.has(file)) files.set(file, new Map());
    const lines = files.get(file);
    for (const l of cls[2].matchAll(/<line number="(\d+)" hits="(\d+)" branch="(True|False)"(?: condition-coverage="[\d.]+% \((\d+)\/(\d+)\)")?/g)) {
      const n = Number(l[1]);
      const prev = lines.get(n) ?? { hits: 0, covered: 0, total: 0 };
      lines.set(n, {
        hits: Math.max(prev.hits, Number(l[2])),
        covered: Math.max(prev.covered, l[4] ? Number(l[4]) : 0),
        total: Math.max(prev.total, l[5] ? Number(l[5]) : 0),
      });
    }
  }
}

const sum = () => ({ lines: 0, linesHit: 0, branches: 0, branchesHit: 0 });
const add = (acc, lines) => {
  for (const v of lines.values()) {
    acc.lines++; if (v.hits > 0) acc.linesHit++;
    acc.branches += v.total; acc.branchesHit += v.covered;
  }
  return acc;
};
const pct = (a, b) => (b === 0 ? "–" : `${((100 * a) / b).toFixed(1)}%`);

const modules = new Map();
const total = sum();
const perFile = [];
for (const [file, lines] of files) {
  const module = file.includes("/") ? file.split("/")[0] : "(gốc)";
  if (!modules.has(module)) modules.set(module, sum());
  add(modules.get(module), lines);
  add(total, lines);
  perFile.push({ file, ...add(sum(), lines) });
}

let md = `# Độ phủ test của Lovespot.Business

Sinh bằng \`scripts/coverage-business.js\` từ ${reports.length} báo cáo coverlet (unit test và integration test chạy trên PostgreSQL).
Một dòng tính là đã phủ nếu bất kỳ bộ test nào chạy qua. Chỉ đo \`Lovespot.Business\`; Api và DataAccess được chạy qua integration
test nhưng không đo ở đây.

**Tổng: dòng ${pct(total.linesHit, total.lines)} (${total.linesHit}/${total.lines}), nhánh ${pct(total.branchesHit, total.branches)} (${total.branchesHit}/${total.branches}).**

## Theo module

| Module | Dòng | Nhánh | Dòng đã phủ / tổng |
| --- | --- | --- | --- |
`;
for (const [m, s] of [...modules].sort((a, b) => a[0].localeCompare(b[0]))) {
  md += `| ${m} | ${pct(s.linesHit, s.lines)} | ${pct(s.branchesHit, s.branches)} | ${s.linesHit}/${s.lines} |\n`;
}

md += `\n## 15 file còn nhiều dòng chưa phủ nhất\n\n| File | Dòng chưa phủ | Dòng | Nhánh |\n| --- | --- | --- | --- |\n`;
for (const f of perFile.sort((a, b) => (b.lines - b.linesHit) - (a.lines - a.linesHit)).slice(0, 15)) {
  md += `| \`${f.file}\` | ${f.lines - f.linesHit} | ${pct(f.linesHit, f.lines)} | ${pct(f.branchesHit, f.branches)} |\n`;
}

// Nhóm use case (SRS) mà mỗi module phục vụ; bảng đầy đủ theo use case ở docs/fe-coverage.md.
const useCases = {
  Accounts: "UC-ACC", Relationships: "UC-MAT", Messaging: "UC-MSG", Places: "UC-PLC", Social: "UC-SOC",
  AiPlans: "UC-AI-01..03", Billing: "UC-AI-04..07 (đang tắt bán gói, BR-AI-18)", Bookings: "UC-BKG",
  Moderation: "UC-MOD", Admin: "UC-ADM, tham số vận hành (BR-ADM-12)", Notifications: "thông báo (mọi nhóm)",
  Jobs: "việc định kỳ (UC-AI-07, UC-BKG-06, UC-MOD-08)",
};
md += "\n## Module và nhóm use case\n\nĐối chiếu từng use case với backend, giao diện, test: `docs/fe-coverage.md`.\n\n"
  + "| Module | Nhóm use case |\n| --- | --- |\n";
for (const [m, uc] of Object.entries(useCases)) md += `| ${m} | ${uc} |\n`;

process.stdout.write(md);
