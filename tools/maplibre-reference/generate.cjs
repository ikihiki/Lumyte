'use strict';
// Usage: node tools/maplibre-reference/generate.cjs /absolute/path/to/node_modules/@maplibre/maplibre-gl-style-spec
const fs = require('node:fs');
const path = require('node:path');
const dir = process.argv[2];
const metadata = JSON.parse(fs.readFileSync(path.join(dir, 'package.json'), 'utf8'));
if (metadata.version !== '27.1.0') throw new Error('Reference version must be 27.1.0');
const spec = require(dir);
const input = JSON.parse(fs.readFileSync(path.join(__dirname, 'cases.json'), 'utf8'));
const cases = input.map((expression, index) => {
  const parsed = spec.expression.createExpression(expression, 'fixtures[' + index + ']');
  if (parsed.result !== 'success') return {expression, error: true};
  try {
    const expected = parsed.value.evaluateWithoutErrorHandling({zoom: 5}, {type: 1, id: 42, properties: {kind: 'park', rank: 2}});
    if (expected instanceof spec.Color) {
      const tolerance = expression[1]?.[0] === 'cubic-bezier' ? 5e-5 : 2e-5;
      return {expression, expectedColor: expected.rgb, tolerance};
    }
    if (typeof expected === 'number' && !Number.isFinite(expected)) return {expression, error: true};
    // The official unit-Bezier solver terminates at x-error1e-6; our existing
    // bounded Mathematics solver is more precise. Tolerance is explicit per fixture.
    const tolerance = expression[0] === 'to-rgba' || (expression[0] === 'interpolate' && expression[1][0] === 'cubic-bezier') ? 5e-6 : undefined;
    return tolerance === undefined ? {expression, expected} : {expression, expected, tolerance};
  } catch { return {expression, error: true}; }
});
const result = {
  reference: '@maplibre/maplibre-gl-style-spec@27.1.0',
  integrity: 'sha512-8EkIhwOdhjhX6HdugboL0JEGQejqln7Xuve7X2sFFU35IUaCgucHRuuO0+0yWSzYEmEa/z4knkpwOYZdrF/wFA==',
  cases
};
fs.writeFileSync(path.join(__dirname, '../../tests/Maps/Lumyte.Maps.Session.Tests/Fixtures/maplibre-expressions.json'), JSON.stringify(result, null, 2) + '\n');
console.log('Generated ' + cases.length + ' official reference cases.');
