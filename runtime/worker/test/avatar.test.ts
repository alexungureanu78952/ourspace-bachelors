import assert from 'node:assert/strict';
import test from 'node:test';
import sharp from 'sharp';
import { processAvatar } from '../src/assets/run.js';

void test('avatar processing produces a square metadata-free WebP', async () => {
  const input = await sharp({
    create: { width: 900, height: 600, channels: 3, background: { r: 40, g: 120, b: 90 } },
  })
    .jpeg()
    .withMetadata({ exif: { IFD0: { Copyright: 'private-location' } } })
    .toBuffer();

  const output = await processAvatar(input);
  const metadata = await sharp(output.bytes).metadata();
  assert.equal(metadata.format, 'webp');
  assert.equal(metadata.width, 512);
  assert.equal(metadata.height, 512);
  assert.equal(metadata.exif, undefined);
  assert.equal(output.width, 512);
  assert.equal(output.height, 512);
  assert.equal(output.sha256.length, 64);
});

void test('avatar processing rejects non-images and oversized pixel counts', async () => {
  await assert.rejects(() => processAvatar(Buffer.from('not an image')), /supported|invalid/i);
  const huge = await sharp({
    create: { width: 6000, height: 6000, channels: 3, background: { r: 0, g: 0, b: 0 } },
  })
    .png()
    .toBuffer();
  await assert.rejects(() => processAvatar(huge), /limit|pixels|supported/i);
});
