import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import sharp from 'sharp';
import { processMedia } from '../src/media/process.js';

const ffmpeg = process.env.WORKER_FFMPEG_PATH ?? 'ffmpeg';
const ffprobe = process.env.WORKER_FFPROBE_PATH ?? 'ffprobe';
let toolAvailable = false;
try {
  execFileSync(ffmpeg, ['-version'], { stdio: 'ignore' });
  execFileSync(ffprobe, ['-version'], { stdio: 'ignore' });
  toolAvailable = true;
} catch {
  toolAvailable = false;
}

void test('media image processing produces metadata-free full and thumb WebP variants', async () => {
  const input = await sharp({
    create: { width: 2400, height: 1200, channels: 3, background: { r: 40, g: 120, b: 90 } },
  })
    .jpeg()
    .withMetadata({ exif: { IFD0: { Copyright: 'private-location' } } })
    .toBuffer();
  const variants = await processMedia('image', 'image/jpeg', input);
  assert.deepEqual(
    variants.map((variant) => variant.name),
    ['full', 'thumb'],
  );
  for (const variant of variants) {
    const metadata = await sharp(variant.bytes).metadata();
    assert.equal(metadata.format, 'webp');
    assert.equal(metadata.exif, undefined);
  }
  const full = variants[0]!;
  const thumb = variants[1]!;
  assert.equal(full.width, 2048);
  assert.equal(full.height, 1024);
  assert.ok((thumb.width ?? 0) <= 512 && (thumb.height ?? 0) <= 512);
  assert.ok(full.bytes.length <= 4 * 1024 * 1024);
  assert.ok(thumb.bytes.length <= 512 * 1024);
});

void test('media image processing rejects non-images, mismatched kinds and oversized input', async () => {
  await assert.rejects(
    () => processMedia('image', 'image/jpeg', Buffer.from('not an image')),
    /supported|invalid/i,
  );
  await assert.rejects(
    () => processMedia('audio', 'image/jpeg', Buffer.from('x')),
    /declared content type/i,
  );
  await assert.rejects(
    () => processMedia('image', 'image/png', Buffer.alloc(5 * 1024 * 1024 + 1)),
    /too large|empty/i,
  );
  const huge = await sharp({
    create: { width: 6000, height: 6000, channels: 3, background: { r: 0, g: 0, b: 0 } },
  })
    .png()
    .toBuffer();
  await assert.rejects(
    () => processMedia('image', 'image/png', huge),
    /limit|pixels|dimensions|supported/i,
  );
});

void test(
  'media audio processing normalizes a short audio input to MP3',
  { skip: !toolAvailable },
  async () => {
    const directory = await mkdtemp(join(tmpdir(), 'ourspace-media-test-'));
    try {
      const inputPath = join(directory, 'input.mp3');
      execFileSync(ffmpeg, [
        '-hide_banner',
        '-loglevel',
        'error',
        '-y',
        '-f',
        'lavfi',
        '-i',
        'sine=frequency=440:duration=1',
        '-c:a',
        'libmp3lame',
        '-b:a',
        '64k',
        inputPath,
      ]);
      const input = await readFile(inputPath);
      const variants = await processMedia('audio', 'audio/mpeg', input);
      assert.equal(variants.length, 1);
      assert.equal(variants[0]!.name, 'audio');
      assert.equal(variants[0]!.contentType, 'audio/mpeg');
      assert.ok(
        variants[0]!.bytes.subarray(0, 3).toString('ascii') === 'ID3' ||
          (variants[0]!.bytes[0] === 0xff && (variants[0]!.bytes[1]! & 0xe0) === 0xe0),
      );
      assert.ok((variants[0]!.durationMs ?? 0) >= 900 && (variants[0]!.durationMs ?? 0) <= 1200);
      assert.ok(variants[0]!.bytes.length <= 5 * 1024 * 1024);
    } finally {
      await rm(directory, { recursive: true, force: true });
    }
  },
);

void test(
  'media video processing normalizes to MP4 plus poster and rejects invalid containers',
  { skip: !toolAvailable },
  async () => {
    const directory = await mkdtemp(join(tmpdir(), 'ourspace-media-test-'));
    try {
      const inputPath = join(directory, 'input.mp4');
      execFileSync(ffmpeg, [
        '-hide_banner',
        '-loglevel',
        'error',
        '-y',
        '-f',
        'lavfi',
        '-i',
        'testsrc=duration=1:size=320x240:rate=10',
        '-f',
        'lavfi',
        '-i',
        'sine=frequency=440:duration=1',
        '-shortest',
        '-c:v',
        'libx264',
        '-pix_fmt',
        'yuv420p',
        '-c:a',
        'aac',
        inputPath,
      ]);
      const input = await readFile(inputPath);
      const variants = await processMedia('video', 'video/mp4', input);
      assert.deepEqual(
        variants.map((variant) => variant.name),
        ['video', 'poster'],
      );
      const video = variants[0]!;
      const poster = variants[1]!;
      assert.equal(video.contentType, 'video/mp4');
      assert.equal(video.bytes.subarray(4, 8).toString('ascii'), 'ftyp');
      assert.ok((video.width ?? 0) <= 1280 && (video.height ?? 0) <= 720);
      assert.ok((video.durationMs ?? 0) >= 900 && (video.durationMs ?? 0) <= 1200);
      assert.ok(video.bytes.length <= 25 * 1024 * 1024);
      assert.equal(poster.contentType, 'image/webp');
      const posterMetadata = await sharp(poster.bytes).metadata();
      assert.equal(posterMetadata.format, 'webp');
      assert.ok((poster.width ?? 0) <= 512 && (poster.height ?? 0) <= 512);
      await assert.rejects(
        () => processMedia('video', 'video/mp4', Buffer.from('not a video')),
        /stream|duration|failed|invalid/i,
      );
    } finally {
      await rm(directory, { recursive: true, force: true });
    }
  },
);

void test('media audio processing rejects mismatched declared content type', async () => {
  await assert.rejects(
    () => processMedia('audio', 'video/mp4', Buffer.from('x')),
    /declared content type/i,
  );
});
