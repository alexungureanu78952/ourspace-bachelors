/** WCAG 2.2 relative-luminance contrast, used for non-blocking document warnings. */

function channel(value: number): number {
  const c = value / 255;
  return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
}

export function luminance(color: string): number {
  const hex = color.slice(1);
  if (!/^[0-9a-f]{6}$/i.test(hex)) throw new Error('Expected a #rrggbb color');
  const red = channel(parseInt(hex.slice(0, 2), 16));
  const green = channel(parseInt(hex.slice(2, 4), 16));
  const blue = channel(parseInt(hex.slice(4, 6), 16));
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

export function contrastRatio(foreground: string, background: string): number {
  const a = luminance(foreground);
  const b = luminance(background);
  const [light, dark] = a > b ? [a, b] : [b, a];
  return (light + 0.05) / (dark + 0.05);
}

export const MIN_TEXT_CONTRAST = 4.5;
