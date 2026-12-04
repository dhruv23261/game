const fs = require('fs'), path = require('path');
const html = fs.readFileSync(process.argv[2], 'utf8');
const m = html.match(/<pre id="out">([\s\S]*?)<\/pre>/);
if (!m || !m[1].trim()) { console.error('no output (page did not finish)'); process.exit(1); }
const data = JSON.parse(m[1].replace(/&quot;/g, '"').replace(/&amp;/g, '&'));
fs.mkdirSync(process.argv[3], { recursive: true });
for (const [k, v] of Object.entries(data.files)) fs.writeFileSync(path.join(process.argv[3], k + '.png'), Buffer.from(v.split(',')[1], 'base64'));
delete data.files;
console.log(JSON.stringify(data, null, 1));
