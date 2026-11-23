#!/usr/bin/env node
// Chọn ảnh minh họa theo danh mục từ Unsplash API (chạy tay một lần; KHÔNG chạy lúc build hay deploy).
// Kết quả: web/src/data/placeholder-photos.json (web hotlink ảnh từ images.unsplash.com, không lưu ảnh vào repo).
//
// Khóa: UNSPLASH_ACCESS_KEY trong file env (mặc định .env.unsplash ở gốc repo, .gitignore chặn bằng luật .env.*). Script chỉ nạp
// biến môi trường từ file đó (process.loadEnvFile), gửi trong header Authorization; không in, không ghi khóa ở đâu.
//
// Hai bước, để người chạy XEM ảnh trước khi chọn (API không biết ảnh có mặt người rõ ràng hay logo):
//   1. node scripts/fetch-placeholders.mjs search --out <ứng-viên.json> [--env-file .env.unsplash]
//      Mỗi danh mục gọi GET /search/photos (orientation=landscape, content_filter=high) với từ khóa đầu; lọc theo mô tả (bỏ ảnh
//      có người, logo, thương hiệu); còn dưới 6 ứng viên thì gọi thêm từ khóa thứ hai. Ghi ứng viên ra file (để NGOÀI repo).
//   2. node scripts/fetch-placeholders.mjs select --candidates <ứng-viên.json> \
//        --pick "Nhà hàng=id1,id2,id3" --pick "Cà phê=..." ... [--env-file .env.unsplash]
//      Gọi links.download_location đúng một lần cho mỗi ảnh được chọn (API Guidelines), rồi ghi web/src/data/placeholder-photos.json.
// In số request đã dùng (cộng dồn cả hai bước). Giới hạn mặc định 16 request; vượt thì dừng.

import { readFileSync, writeFileSync, mkdirSync, existsSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const OUT_JSON = resolve(ROOT, 'web/src/data/placeholder-photos.json');
const API = 'https://api.unsplash.com';
const UTM = 'utm_source=lovespot&utm_medium=referral';
const MAX_REQUESTS = 16;
const PER_CATEGORY = 3;

const CATEGORIES = [
  { name: 'Nhà hàng', queries: ['vietnamese restaurant interior', 'restaurant table dinner'] },
  { name: 'Cà phê', queries: ['coffee shop interior', 'latte cafe'] },
  { name: 'Bánh & tráng miệng', queries: ['dessert cake cafe', 'pastry'] },
  { name: 'Trà sữa', queries: ['bubble tea'] }
];

// Mô tả có các từ này thì bỏ (người, mặt, logo, thương hiệu, chữ). Vẫn phải xem ảnh bằng mắt trước khi chọn.
const REJECT = /\b(person|people|man|men|woman|women|girl|boy|child|kid|face|portrait|selfie|couple|barista|chef|waiter|waitress|holding|hand|hands|logo|brand|sign|signage|text|starbucks|mcdonald|menu board)\b/i;

function args() {
  const [cmd, ...rest] = process.argv.slice(2);
  const opts = { cmd, picks: [] };
  for (let i = 0; i < rest.length; i++) {
    const k = rest[i];
    const v = rest[i + 1];
    if (k === '--out') opts.out = v;
    else if (k === '--candidates') opts.candidates = v;
    else if (k === '--env-file') opts.envFile = v;
    else if (k === '--pick') opts.picks.push(v);
    else continue;
    i++;
  }
  return opts;
}

function loadKey(envFile) {
  const file = resolve(envFile ?? resolve(ROOT, '.env.unsplash'));
  if (!existsSync(file)) fail(`không thấy file khóa ${file}`);
  process.loadEnvFile(file);
  if (!process.env.UNSPLASH_ACCESS_KEY) fail('file khóa không có UNSPLASH_ACCESS_KEY');
}

function fail(msg) {
  console.error(`LỖI: ${msg}`);
  process.exit(1);
}

let used = 0;
async function call(url) {
  if (used >= MAX_REQUESTS) fail(`đã dùng ${used} request (giới hạn ${MAX_REQUESTS}); dừng.`);
  used++;
  const res = await fetch(url, {
    headers: { Authorization: `Client-ID ${process.env.UNSPLASH_ACCESS_KEY}`, 'Accept-Version': 'v1' }
  });
  // Không in URL kèm tham số hay header: chỉ in mã trạng thái.
  if (!res.ok) fail(`Unsplash trả ${res.status} (${new URL(url).pathname})`);
  return res.json();
}

/** urls.regular giữ nguyên (host images.unsplash.com, ixid...), chỉ đặt w=800, q=70, fm=webp. */
function sized(regular) {
  const u = new URL(regular);
  u.searchParams.set('w', '800');
  u.searchParams.set('q', '70');
  u.searchParams.set('fm', 'webp');
  return u.toString();
}

const withUtm = (link) => `${link}${link.includes('?') ? '&' : '?'}${UTM}`;

function candidate(p, category, query) {
  return {
    category,
    query,
    id: p.id,
    url: sized(p.urls.regular),
    preview: p.urls.small,
    alt: p.alt_description ?? null,
    description: p.description ?? null,
    blur_hash: p.blur_hash ?? null,
    width: p.width,
    height: p.height,
    author: p.user.name,
    author_url: withUtm(p.user.links.html),
    photo_url: withUtm(p.links.html),
    download_location: p.links.download_location
  };
}

async function search(opts) {
  if (!opts.out) fail('thiếu --out <file ứng viên> (để ngoài repo)');
  if (resolve(opts.out).startsWith(ROOT)) fail('file ứng viên phải nằm ngoài repo');
  loadKey(opts.envFile);
  const all = [];
  for (const c of CATEGORIES) {
    const kept = [];
    for (const q of c.queries) {
      const params = new URLSearchParams({ query: q, orientation: 'landscape', content_filter: 'high', per_page: '15' });
      const data = await call(`${API}/search/photos?${params}`);
      for (const p of data.results) {
        const text = `${p.alt_description ?? ''} ${p.description ?? ''}`;
        if (REJECT.test(text) || kept.some((k) => k.id === p.id) || all.some((k) => k.id === p.id)) continue;
        kept.push(candidate(p, c.name, q));
      }
      if (kept.length >= 6) break;
    }
    console.log(`${c.name}: ${kept.length} ứng viên`);
    all.push(...kept);
  }
  mkdirSync(dirname(resolve(opts.out)), { recursive: true });
  writeFileSync(opts.out, JSON.stringify({ requests: used, candidates: all }, null, 2));
  console.log(`Đã ghi ${all.length} ứng viên vào ${opts.out}. Request đã dùng: ${used}.`);
}

async function select(opts) {
  if (!opts.candidates) fail('thiếu --candidates <file ứng viên>');
  const { requests, candidates } = JSON.parse(readFileSync(opts.candidates, 'utf8'));
  used = requests;
  const chosen = {};
  for (const pick of opts.picks) {
    const [category, ids] = pick.split('=');
    if (!CATEGORIES.some((c) => c.name === category)) fail(`danh mục lạ: ${category}`);
    chosen[category] = ids.split(',').map((id) => {
      const c = candidates.find((x) => x.id === id.trim() && x.category === category);
      if (!c) fail(`không có ứng viên ${id} trong danh mục ${category}`);
      return c;
    });
    if (chosen[category].length !== PER_CATEGORY) fail(`${category}: cần đúng ${PER_CATEGORY} ảnh`);
  }
  for (const c of CATEGORIES) if (!chosen[c.name]) fail(`chưa chọn ảnh cho ${c.name}`);

  loadKey(opts.envFile);
  // API Guidelines: báo lượt tải đúng một lần cho mỗi ảnh được dùng.
  for (const list of Object.values(chosen)) for (const c of list) await call(c.download_location);

  const out = {
    source: 'Unsplash API (scripts/fetch-placeholders.mjs). Hotlink từ images.unsplash.com; ghi công tác giả theo Unsplash Guidelines.',
    unsplash_url: `https://unsplash.com/?${UTM}`,
    categories: Object.fromEntries(
      Object.entries(chosen).map(([category, list]) => [
        category,
        list.map((c) => ({
          id: c.id,
          url: c.url,
          alt_description: c.alt,
          blur_hash: c.blur_hash,
          author: c.author,
          author_url: c.author_url,
          photo_url: c.photo_url
        }))
      ])
    )
  };
  mkdirSync(dirname(OUT_JSON), { recursive: true });
  writeFileSync(OUT_JSON, JSON.stringify(out, null, 2) + '\n');
  console.log(`Đã ghi ${OUT_JSON}. Request đã dùng (cả hai bước): ${used}.`);
}

const opts = args();
if (opts.cmd === 'search') await search(opts);
else if (opts.cmd === 'select') await select(opts);
else fail('cách dùng: node scripts/fetch-placeholders.mjs search --out <file> | select --candidates <file> --pick "<danh mục>=id1,id2,id3" ...');
