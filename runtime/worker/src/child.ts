// Child-process entry point: one JSON request on stdin, one JSON result on stdout. The parent starts it with an
// empty environment, Node's permission model, a heap limit and a hard timeout; it holds no credentials.
import { runAttempt } from './attempt.js';
import type { AttemptRequest } from './protocol.js';

const chunks: Buffer[] = [];
for await (const chunk of process.stdin) chunks.push(chunk as Buffer);
const request = JSON.parse(Buffer.concat(chunks).toString('utf8')) as AttemptRequest;
process.stdout.write(JSON.stringify(runAttempt(request)));
