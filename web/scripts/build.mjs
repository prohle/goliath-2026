import { build, context } from 'esbuild';
import { cpSync, mkdirSync, rmSync } from 'node:fs';

const serve = process.argv.includes('--serve');
const options = {
  entryPoints: ['src/main.ts'],
  bundle: true,
  format: 'esm',
  target: 'es2022',
  outfile: 'dist/main.js',
  minify: !serve,
  sourcemap: serve,
  logLevel: 'info',
};

if (serve) {
  mkdirSync('dist', { recursive: true });
  cpSync('index.html', 'dist/index.html');
  const ctx = await context(options);
  await ctx.watch();
  const { port } = await ctx.serve({ servedir: 'dist', port: 5173 });
  console.log(`dev server: http://localhost:${port}`);
} else {
  rmSync('dist', { recursive: true, force: true });
  mkdirSync('dist', { recursive: true });
  cpSync('index.html', 'dist/index.html');
  await build(options);
}
