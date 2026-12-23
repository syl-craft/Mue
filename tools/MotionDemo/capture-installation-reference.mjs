// Rendu statique de la maquette x-dc, sans son support.js ni aucun accès réseau.
// Usage: node capture-installation-reference.mjs <Main.dc.html> <dossier-sortie>
import fs from 'node:fs/promises';
import path from 'node:path';
import vm from 'node:vm';
import { chromium } from 'playwright';

const [file, output] = process.argv.slice(2);
if (!file || !output) throw new Error('Indiquer la maquette et le dossier de sortie.');
const html = await fs.readFile(file, 'utf8');
const logic = html.match(/<script type="text\/x-dc"[^>]*>([\s\S]*?)<\/script>/)[1];
const Component = vm.runInNewContext(logic + '\nComponent;', {
  DCLogic: class { constructor(props) { this.props = props; } },
  matchMedia: () => ({ matches: true }),
});
const browser = await chromium.launch({ headless: true });
try {
  const page = await browser.newPage({ viewport: { width: 720, height: 660 }, reducedMotion: 'reduce' });
  await page.route('**/*', route => route.abort());
  for (const dark of [false, true]) {
    const folder = path.resolve(output, dark ? 'sombre' : 'clair');
    await fs.mkdir(folder, { recursive: true });
    for (const phase of ['recherche', 'a-fermer', 'fermeture', 'relance', 'installation', 'installe', 'echec']) {
      const component = new Component({ sombre: dark });
      const state = component.state;
      state.phase = ({ recherche: 'scan', 'a-fermer': 'blockers', fermeture: 'closing', relance: 'closing', installation: 'install', installe: 'done', echec: 'failed' })[phase];
      if (phase === 'fermeture') Object.values(state.rows).forEach((row, i) => { if (i < 3) { row.st = 'closed'; row.meta = 'fermé'; } else if (i === 3) row.st = 'closing'; });
      if (phase === 'relance') { Object.values(state.rows).forEach(row => { row.st = 'closed'; row.meta = 'fermé'; }); state.rows.c1 = { st: 'back', meta: 'relancé · essai 2 sur 3' }; }
      if (phase === 'installation') state.step = 2;
      if (phase === 'installe') state.step = 4;
      if (phase === 'echec') { state.step = 3; state.stepFail = true; }
      const values = JSON.parse(JSON.stringify(component.renderVals()));
      await page.setContent(html.replace(/<script\b[^>]*>[\s\S]*?<\/script>/g, ''));
      await page.addStyleTag({ content: "*,*::before,*::after { animation: none !important; transition: none !important; }" });
      await page.evaluate(values => {
        const root = document.querySelector('x-dc');
        const evaluate = (expression, scope) => Function('scope', 'with(scope) { return (' + expression + '); }')(scope);
        const value = (text, scope) => evaluate(text.replace(/^\s*{{|}}\s*$/g, ''), scope);
        const expand = (node, scope) => {
          if (node.nodeType === Node.TEXT_NODE) { node.textContent = node.textContent.replace(/{{(.*?)}}/g, (_, expr) => evaluate(expr, scope) ?? ''); return; }
          if (node.nodeType !== Node.ELEMENT_NODE) return;
          if (node.localName === 'sc-if') {
            if (value(node.getAttribute('value'), scope)) { [...node.childNodes].forEach(child => expand(child, scope)); node.replaceWith(...node.childNodes); } else node.remove();
            return;
          }
          if (node.localName === 'sc-for') {
            const children = [...node.childNodes]; const alias = node.getAttribute('as'); const fragment = document.createDocumentFragment();
            for (const item of value(node.getAttribute('list'), scope)) for (const child of children) { const clone = child.cloneNode(true); fragment.append(clone); expand(clone, { ...scope, [alias]: item }); }
            node.replaceWith(fragment); return;
          }
          for (const attribute of [...node.attributes]) {
            if (/^on/i.test(attribute.name) || attribute.name.startsWith('hint-')) { node.removeAttribute(attribute.name); continue; }
            const text = attribute.value.replace(/{{(.*?)}}/g, (_, expr) => evaluate(expr, scope) ?? '');
            if (['disabled', 'checked'].includes(attribute.name) && text === 'false') node.removeAttribute(attribute.name); else node.setAttribute(attribute.name, text);
          }
          [...node.childNodes].forEach(child => expand(child, scope));
        };
        expand(root, values);
      }, values);
      await page.screenshot({ path: path.join(folder, phase + '.png') });
      await page.screenshot({ path: path.join(folder, phase + '-client.png'), clip: { x: 0, y: 32, width: 720, height: 628 } });
    }
  }
} finally { await browser.close(); }
console.log(path.resolve(output));
