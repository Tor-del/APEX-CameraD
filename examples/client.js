// Node.js 22+. A read token is sufficient. No dependencies.
const base = 'http://127.0.0.1:17381';
const token = process.env.APEX_CAMERA_TOKEN;
if (!token) throw new Error('Set APEX_CAMERA_TOKEN to the individual token received through pairing');
const status = await fetch(`${base}/api/v1/status`, { headers: { Authorization: `Bearer ${token}` } });
if (!status.ok) throw new Error(`HTTP ${status.status}`);
console.log(await status.json());
const ws = new WebSocket(`${base.replace('http:', 'ws:')}/api/v1/events?token=${encodeURIComponent(token)}&types=tracking,presence,recognition,status&hz=10`);
ws.addEventListener('message', event => console.log(JSON.parse(event.data)));
ws.addEventListener('error', () => console.error('Connection failed'));
