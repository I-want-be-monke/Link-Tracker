import grpc from 'k6/net/grpc';
import { check, sleep } from 'k6';

// Run against an existing chat on a local test instance of Scrapper.
// k6 run -e CHAT_ID=900001 performance-tests/k6/scenarios.js
const client = new grpc.Client();
client.load(['../../src/LinkTracker.Messaging.Contracts/Protos'], 'links.proto');
const chatId = __ENV.CHAT_ID;
if (!chatId || !/^[1-9][0-9]*$/.test(chatId)) {
  throw new Error('Provide a positive CHAT_ID from the test database.');
}

export const options = {
  vus: 2,
  duration: '30s',
  thresholds: { checks: ['rate>0.99'] },
};

export default function () {
  if (__ITER === 0) {
    client.connect(__ENV.GRPC_ADDRESS || '127.0.0.1:5002', { plaintext: true });
  }
  const response = client.invoke('scrapper.LinkService/GetLinksByChatId', { chatId });
  check(response, {
    'gRPC OK': r => r && r.status === grpc.StatusOK,
    'only requested chat': r => r && r.message && (r.message.links || []).every(link => String(link.chatId) === chatId),
  });
  sleep(0.1);
}
