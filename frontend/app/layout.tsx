import type { Metadata } from 'next';
import '@fontsource-variable/inter/index.css';
import '@fontsource-variable/lora/index.css';
import './globals.css';
import { I18nProvider } from '../shared/i18n';
import { ThemeProvider } from '../shared/theme/ThemeProvider';

export const metadata: Metadata = {
  title: 'OurSpace',
  description: 'Your space, your story.',
};

const themeScript = `
(function () {
  try {
    var stored = localStorage.getItem('ourspace-theme');
    var theme = stored === 'light' || stored === 'dark'
      ? stored
      : window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
    document.documentElement.dataset.theme = theme;
    document.documentElement.style.colorScheme = theme;
  } catch (error) {}
})();
`;

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: themeScript }} />
      </head>
      <body>
        <ThemeProvider>
          <I18nProvider>{children}</I18nProvider>
        </ThemeProvider>
      </body>
    </html>
  );
}
