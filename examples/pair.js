// Node.js 22+. Run explicitly when the user chooses Connect in your app.
const base = 'http://127.0.0.1:17381';
async function post(path, body) {
  const response = await fetch(base + path, { method: 'POST', headers: {'Content-Type': 'application/json'}, body: JSON.stringify(body) });
  const value = await response.json().catch(() => ({}));
  return {response, value};
}
const {response, value: request} = await post('/api/v1/access/requests', {appName: 'APEX CameraD JavaScript example', scope: 'read', gestures: [{key: 'example.like', name: 'Like for my app', module: 'hands', gesture: 'thumbs_up', side: 'right'}]});
if (response.status !== 202) throw new Error(`Access request failed: HTTP ${response.status}`);
console.log(`Compare code ${request.userCode} in APEX CameraD, then approve or decline.`);
const expires = Date.now() + request.expiresIn * 1000;
let interval = request.interval * 1000;
while (Date.now() < expires) {
  await new Promise(resolve => setTimeout(resolve, interval));
  const {response, value} = await post('/api/v1/access/token', {requestId: request.requestId, requestSecret: request.requestSecret});
  if (response.status === 202) continue;
  if (response.status === 429) { interval += 1000; continue; }
  if (!response.ok) throw new Error(`Access not granted: ${value.state ?? response.status}`);
  // Keep this in memory for the demo. Production apps should use secure credential storage.
  const status = await fetch(base + '/api/v1/status', {headers: {Authorization: `Bearer ${value.accessToken}`}});
  if (!status.ok) throw new Error(`Status request failed: HTTP ${status.status}`);
  console.log('Connected. Individual token received (not printed).');
  console.log('Approved gesture rule IDs:', value.gestures);
  console.log(await status.json());
  process.exit(0);
}
throw new Error('Access request expired');
