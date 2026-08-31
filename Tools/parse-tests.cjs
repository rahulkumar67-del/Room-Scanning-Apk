// Summarises a Unity EditMode test-results XML.
// Only reports leaf <test-case> nodes; suite nodes carry a generic rollup message
// that is easy to mistake for a real failure.
const fs = require('fs');
const file = process.argv[2];
if (!file || !fs.existsSync(file)) { console.error('usage: parse-tests.cjs <results.xml>'); process.exit(2); }
const xml = fs.readFileSync(file, 'utf8');

const head = (xml.match(/<test-run\b[^>]*>/) || [''])[0];
const g = (k) => (head.match(new RegExp(k + '="([0-9]+)"')) || [])[1] || '?';
console.log(`total=${g('total')} passed=${g('passed')} failed=${g('failed')} skipped=${g('skipped')}`);

const cases = [...xml.matchAll(/<test-case\b([^>]*)>([\s\S]*?)<\/test-case>|<test-case\b([^>]*)\/>/g)];
let shown = 0;
for (const m of cases) {
  const attrs = m[1] || m[3] || '';
  const body = m[2] || '';
  if (!/result="Failed"/.test(attrs)) continue;
  const name = (attrs.match(/fullname="([^"]*)"/) || [])[1] || '?';
  const msg = (body.match(/<message><!\[CDATA\[([\s\S]*?)\]\]><\/message>/) || [])[1];
  const st = (body.match(/<stack-trace><!\[CDATA\[([\s\S]*?)\]\]><\/stack-trace>/) || [])[1];
  console.log(`\nFAIL ${name}`);
  if (msg) console.log('  ' + msg.trim().split('\n').join('\n  '));
  if (st) console.log('  at ' + st.trim().split('\n')[0]);
  shown++;
}
if (shown === 0) console.log('\nNo failing test cases.');
