// Node.js with native WebSocket support. Set APEX_CAMERA_TOKEN to a read token.
// The built-in thumbs-up gesture is available once hand recognition is enabled.
// Use the actual event name from GET /api/v1/recognition/rules if customized.
const token = process.env.APEX_CAMERA_TOKEN;
if (!token) throw new Error('Set APEX_CAMERA_TOKEN to your API read token');
const url = new URL('ws://127.0.0.1:17381/api/v1/events');
url.searchParams.set('token', token);
url.searchParams.set('types', 'recognition');
if (process.env.APEX_CAMERA_RULE_ID) url.searchParams.set('ruleIds', process.env.APEX_CAMERA_RULE_ID);
else url.searchParams.set('names', 'hands_thumbs_up');
url.searchParams.set('side', process.env.APEX_CAMERA_SIDE || 'any');
const socket = new WebSocket(url);
socket.addEventListener('message', ({ data }) => {
  const event = JSON.parse(data);
  console.log(event.name, event.module, event.matchedSides, event.score);
});
socket.addEventListener('close', () => console.log('Disconnected'));
socket.addEventListener('error', () => console.error('Connection failed'));
