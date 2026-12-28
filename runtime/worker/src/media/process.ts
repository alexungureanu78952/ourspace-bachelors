import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { promisify } from 'node:util';
import sharp from 'sharp';

const execFileAsync = promisify(execFile);

export type MediaKind = 'image' | 'audio' | 'video';

export interface ProcessedMediaVariant {
  name: string;
  contentType: string;
  bytes: Buffer;
  width?: number;
  height?: number;
  durationMs?: number;
}

export const MEDIA_LIMITS = {
  image: { inputBytes: 5 * 1024 * 1024, maxPixels: 16_000_000, maxEdge: 4096 },
  audio: { inputBytes: 10 * 1024 * 1024, maxDurationMs: 300_000, outputBytes: 5 * 1024 * 1024 },
  video: {
    inputBytes: 50 * 1024 * 1024,
    maxDurationMs: 60_000,
    outputBytes: 25 * 1024 * 1024,
    posterBytes: 512 * 1024,
  },
} as const;

const IMAGE_FULL_MAX = 4 * 1024 * 1024;
const IMAGE_THUMB_MAX = 512 * 1024;

function ffmpegPath(): string {
  return process.env.WORKER_FFMPEG_PATH ?? 'ffmpeg';
}

function ffprobePath(): string {
  return process.env.WORKER_FFPROBE_PATH ?? 'ffprobe';
}

function sha256(bytes: Buffer): string {
  return createHash('sha256').update(bytes).digest('hex');
}

async function runTool(file: string, args: string[], timeoutMs: number): Promise<string> {
  try {
    const { stdout } = await execFileAsync(file, args, {
      timeout: timeoutMs,
      maxBuffer: 4 * 1024 * 1024,
      windowsHide: true,
    });
    return stdout;
  } catch (error) {
    if (error instanceof Error && 'killed' in error && error.killed) {
      throw new Error('Media processing exceeded its time limit.');
    }
    throw new Error(
      'Media processing tool failed: ' +
        (error instanceof Error ? error.message.slice(0, 300) : 'unknown'),
    );
  }
}

interface ProbeResult {
  durationMs: number;
  audioStream: { channels: number } | undefined;
  videoStream: { width: number; height: number } | undefined;
}

async function probe(inputPath: string): Promise<ProbeResult> {
  const stdout = await runTool(
    ffprobePath(),
    ['-v', 'error', '-print_format', 'json', '-show_format', '-show_streams', inputPath],
    15_000,
  );
  let parsed: {
    format?: { duration?: string | number };
    streams?: Array<{
      codec_type?: string;
      width?: number;
      height?: number;
      channels?: number;
      duration?: string | number;
    }>;
  };
  try {
    parsed = JSON.parse(stdout) as typeof parsed;
  } catch {
    throw new Error('ffprobe returned malformed metadata.');
  }
  const streams = parsed.streams ?? [];
  const video = streams.find((stream) => stream.codec_type === 'video');
  const audio = streams.find((stream) => stream.codec_type === 'audio');
  const durationValue = parsed.format?.duration ?? video?.duration ?? audio?.duration;
  const durationSeconds = Number(durationValue);
  const durationMs =
    Number.isFinite(durationSeconds) && durationSeconds > 0
      ? Math.round(durationSeconds * 1000)
      : 0;
  return {
    durationMs,
    audioStream: audio ? { channels: Number(audio.channels ?? 1) } : undefined,
    videoStream:
      video && typeof video.width === 'number' && typeof video.height === 'number'
        ? { width: video.width, height: video.height }
        : undefined,
  };
}

function requireMagic(bytes: Buffer, contentType: string): void {
  const isWebp =
    bytes.length >= 12 &&
    bytes.subarray(0, 4).toString('ascii') === 'RIFF' &&
    bytes.subarray(8, 12).toString('ascii') === 'WEBP';
  const isMp3 =
    bytes.length >= 3 &&
    (bytes.subarray(0, 3).toString('ascii') === 'ID3' ||
      (bytes[0] === 0xff && (bytes[1]! & 0xe0) === 0xe0));
  const isMp4 = bytes.length >= 12 && bytes.subarray(4, 8).toString('ascii') === 'ftyp';
  if (contentType === 'image/webp' && !isWebp)
    throw new Error('The processed image is not a WebP file.');
  if (contentType === 'audio/mpeg' && !isMp3)
    throw new Error('The processed audio is not an MP3 file.');
  if (contentType === 'video/mp4' && !isMp4)
    throw new Error('The processed video is not an MP4 file.');
}

async function processImage(input: Buffer): Promise<ProcessedMediaVariant[]> {
  const limits = MEDIA_LIMITS.image;
  if (input.length === 0 || input.length > limits.inputBytes) {
    throw new Error('The uploaded image is empty or too large.');
  }
  const image = sharp(input, {
    limitInputPixels: limits.maxPixels,
    failOn: 'error',
    animated: false,
  });
  const metadata = await image.metadata();
  if (!metadata.format || !['jpeg', 'png', 'webp'].includes(metadata.format)) {
    throw new Error('Only JPEG, PNG and WebP images are supported.');
  }
  if ((metadata.pages ?? 1) > 1) throw new Error('Animated images are not supported.');
  const width = metadata.width ?? 0;
  const height = metadata.height ?? 0;
  if (width < 1 || height < 1 || width > limits.maxEdge || height > limits.maxEdge) {
    throw new Error('Image dimensions are outside the supported limits.');
  }

  const fullBuf = await sharp(input, {
    limitInputPixels: limits.maxPixels,
    failOn: 'error',
    animated: false,
  })
    .rotate()
    .resize({ width: 2048, height: 2048, fit: 'inside', withoutEnlargement: true })
    .webp({ quality: 82, effort: 4 })
    .toBuffer();
  const fullMeta = await sharp(fullBuf).metadata();
  if (!fullMeta.width || !fullMeta.height || fullBuf.length > IMAGE_FULL_MAX) {
    throw new Error('The processed full image exceeds its limits.');
  }
  const thumbBuf = await sharp(fullBuf)
    .resize({ width: 512, height: 512, fit: 'inside', withoutEnlargement: true })
    .webp({ quality: 78, effort: 4 })
    .toBuffer();
  const thumbMeta = await sharp(thumbBuf).metadata();
  if (!thumbMeta.width || !thumbMeta.height || thumbBuf.length > IMAGE_THUMB_MAX) {
    throw new Error('The processed thumbnail exceeds its limits.');
  }
  requireMagic(fullBuf, 'image/webp');
  requireMagic(thumbBuf, 'image/webp');
  return [
    {
      name: 'full',
      contentType: 'image/webp',
      bytes: fullBuf,
      width: fullMeta.width,
      height: fullMeta.height,
    },
    {
      name: 'thumb',
      contentType: 'image/webp',
      bytes: thumbBuf,
      width: thumbMeta.width,
      height: thumbMeta.height,
    },
  ];
}

async function processAudio(input: Buffer, directory: string): Promise<ProcessedMediaVariant[]> {
  const limits = MEDIA_LIMITS.audio;
  if (input.length === 0 || input.length > limits.inputBytes) {
    throw new Error('The uploaded audio is empty or too large.');
  }
  const source = join(directory, 'input');
  const output = join(directory, 'output.mp3');
  await writeFile(source, input);
  const sourceProbe = await probe(source);
  if (!sourceProbe.audioStream) throw new Error('The uploaded file has no audio stream.');
  if (sourceProbe.durationMs < 1 || sourceProbe.durationMs > limits.maxDurationMs) {
    throw new Error('Audio duration is outside the supported limits.');
  }
  const channels = sourceProbe.audioStream.channels > 1 ? 2 : 1;
  await runTool(
    ffmpegPath(),
    [
      '-nostdin',
      '-hide_banner',
      '-loglevel',
      'error',
      '-y',
      '-i',
      source,
      '-map',
      '0:a:0',
      '-vn',
      '-map_metadata',
      '-1',
      '-c:a',
      'libmp3lame',
      '-b:a',
      '128k',
      '-ar',
      '44100',
      '-ac',
      String(channels),
      '-fs',
      String(limits.outputBytes),
      output,
    ],
    120_000,
  );
  const bytes = await readFile(output);
  if (bytes.length === 0 || bytes.length > limits.outputBytes) {
    throw new Error('The processed audio exceeds its size limit.');
  }
  requireMagic(bytes, 'audio/mpeg');
  const outputProbe = await probe(output);
  const durationMs = outputProbe.durationMs || sourceProbe.durationMs;
  if (durationMs < 1 || durationMs > limits.maxDurationMs) {
    throw new Error('The processed audio has an unsupported duration.');
  }
  return [{ name: 'audio', contentType: 'audio/mpeg', bytes, durationMs }];
}

async function processVideo(input: Buffer, directory: string): Promise<ProcessedMediaVariant[]> {
  const limits = MEDIA_LIMITS.video;
  if (input.length === 0 || input.length > limits.inputBytes) {
    throw new Error('The uploaded video is empty or too large.');
  }
  const source = join(directory, 'input');
  const output = join(directory, 'output.mp4');
  const posterSource = join(directory, 'poster.png');
  await writeFile(source, input);
  const sourceProbe = await probe(source);
  if (!sourceProbe.videoStream) throw new Error('The uploaded file has no video stream.');
  if (sourceProbe.durationMs < 1 || sourceProbe.durationMs > limits.maxDurationMs) {
    throw new Error('Video duration is outside the supported limits.');
  }
  const inputWidth = sourceProbe.videoStream.width;
  const inputHeight = sourceProbe.videoStream.height;
  if (
    inputWidth < 1 ||
    inputHeight < 1 ||
    Math.max(inputWidth, inputHeight) > 1920 ||
    Math.min(inputWidth, inputHeight) > 1080
  ) {
    throw new Error('Video dimensions are outside the supported limits.');
  }
  await runTool(
    ffmpegPath(),
    [
      '-nostdin',
      '-hide_banner',
      '-loglevel',
      'error',
      '-y',
      '-filter_threads',
      '1',
      '-i',
      source,
      '-map',
      '0:v:0',
      '-map',
      '0:a:0?',
      '-map_metadata',
      '-1',
      '-vf',
      "scale='min(1280,iw)':'min(720,ih)':force_original_aspect_ratio=decrease,scale=trunc(iw/2)*2:trunc(ih/2)*2",
      '-r',
      '30',
      '-c:v',
      'libx264',
      '-preset',
      'veryfast',
      '-crf',
      '24',
      '-pix_fmt',
      'yuv420p',
      '-threads',
      '2',
      '-c:a',
      'aac',
      '-b:a',
      '128k',
      '-movflags',
      '+faststart',
      '-fs',
      String(limits.outputBytes),
      output,
    ],
    240_000,
  );
  const videoBytes = await readFile(output);
  if (videoBytes.length === 0 || videoBytes.length > limits.outputBytes) {
    throw new Error('The processed video exceeds its size limit.');
  }
  requireMagic(videoBytes, 'video/mp4');
  const outputProbe = await probe(output);
  if (
    !outputProbe.videoStream ||
    Math.max(outputProbe.videoStream.width, outputProbe.videoStream.height) > 1280 ||
    Math.min(outputProbe.videoStream.width, outputProbe.videoStream.height) > 720 ||
    outputProbe.durationMs < 1 ||
    outputProbe.durationMs > limits.maxDurationMs
  ) {
    throw new Error('The processed video has unsupported dimensions or duration.');
  }

  await runTool(
    ffmpegPath(),
    [
      '-nostdin',
      '-hide_banner',
      '-loglevel',
      'error',
      '-y',
      '-filter_threads',
      '1',
      '-ss',
      '0',
      '-i',
      output,
      '-frames:v',
      '1',
      '-vf',
      "scale='min(512,iw)':'min(512,ih)':force_original_aspect_ratio=decrease",
      posterSource,
    ],
    60_000,
  );
  const posterPng = await readFile(posterSource);
  const posterBytes = await sharp(posterPng).webp({ quality: 80, effort: 4 }).toBuffer();
  const posterMeta = await sharp(posterBytes).metadata();
  if (!posterMeta.width || !posterMeta.height || posterBytes.length > limits.posterBytes) {
    throw new Error('The processed video poster exceeds its limits.');
  }
  requireMagic(posterBytes, 'image/webp');
  return [
    {
      name: 'video',
      contentType: 'video/mp4',
      bytes: videoBytes,
      width: outputProbe.videoStream.width,
      height: outputProbe.videoStream.height,
      durationMs: outputProbe.durationMs,
    },
    {
      name: 'poster',
      contentType: 'image/webp',
      bytes: posterBytes,
      width: posterMeta.width,
      height: posterMeta.height,
    },
  ];
}

export async function processMedia(
  kind: MediaKind,
  declaredContentType: string,
  input: Buffer,
): Promise<ProcessedMediaVariant[]> {
  const allowed =
    kind === 'image'
      ? ['image/jpeg', 'image/png', 'image/webp']
      : kind === 'audio'
        ? ['audio/mpeg', 'audio/ogg', 'audio/mp4', 'audio/x-m4a', 'audio/aac']
        : ['video/mp4', 'video/webm'];
  if (!allowed.includes(declaredContentType.toLowerCase())) {
    throw new Error('The declared content type does not match the media kind.');
  }
  if (kind === 'image') return processImage(input);
  let directory: string | undefined;
  try {
    directory = await mkdtemp(join(tmpdir(), 'ourspace-media-'));
    return kind === 'audio'
      ? await processAudio(input, directory)
      : await processVideo(input, directory);
  } finally {
    if (directory) await rm(directory, { recursive: true, force: true }).catch(() => undefined);
  }
}

export { sha256 };
