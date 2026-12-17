import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import vm from 'node:vm';

const source = await readFile(new URL('../Lumyte.Documentation.Site/Assets/playground.js', import.meta.url), 'utf8');
const context = vm.createContext({});
vm.runInContext(source.replace(/^export /gmu, '') + '\nglobalThis.formatSnippet = snippet;', context);
const story = {
    Source:'LineChart(__LUMYTE_ARGS__)', Component:'LineChart(__LUMYTE_ARGS__)', Fixed:['viewport: initial'],
    Fields:[
        {Name:'navigation',Type:'ChartNavigation?',Owner:'LineChart',Kind:'object',Nullable:true,Default:null,Initial:null,Choices:['panAxes','zoomAxes','zoomSensitivity']},
        {Name:'navigation.panAxes',Type:'ChartNavigationAxes',Owner:'LineChart',Kind:'enum',Default:'Both',Initial:'Both',Choices:['None','X','Y','Both']},
        {Name:'navigation.zoomAxes',Type:'ChartNavigationAxes',Owner:'LineChart',Kind:'enum',Default:'Both',Initial:'Both',Choices:['None','X','Y','Both']},
        {Name:'navigation.zoomSensitivity',Type:'double',Owner:'LineChart',Kind:'number',Default:'0.0025',Initial:'0.0025',Choices:[]},
    ],
};
const values = Object.fromEntries(story.Fields.map(f => [f.Name,f.Initial]));
test('nullable settings remain absent until enabled and never emit dotted arguments', () => {
    assert.equal(context.formatSnippet(story, values, false), 'LineChart(\n    viewport: initial)');
    const code = context.formatSnippet(story, {...values,navigation:'true','navigation.panAxes':'X'}, false);
    assert.match(code, /navigation: new ChartNavigation\(panAxes: ChartNavigationAxes.X, zoomAxes: ChartNavigationAxes.Both, zoomSensitivity: 0.0025\)/);
    assert.ok(!code.includes('navigation.panAxes:'));
});
test('scalar child edits survive disabling and re-enabling an optional settings group', () => {
    const state = {...values,navigation:'true','navigation.zoomSensitivity':'0.004'};
    assert.match(context.formatSnippet(story,state,true), /zoomSensitivity: 0.004/);
    state.navigation = null;
    assert.ok(!context.formatSnippet(story,state,true).includes('ChartNavigation'));
    state.navigation = 'true';
    assert.match(context.formatSnippet(story,state,true), /zoomSensitivity: 0.004/);
});

test('constructor argument and enum member keywords are escaped in copied C#', () => {
    const reserved = {Source:'Example(__LUMYTE_ARGS__)',Component:'Example(__LUMYTE_ARGS__)',Fixed:[],Fields:[
        {Name:'options',Type:'Options?',Kind:'object',Nullable:true,Default:null,Choices:['event']},
        {Name:'options.event',Type:'Mode',Kind:'enum',Choices:['default']},
    ]};
    assert.match(context.formatSnippet(reserved,{options:'true','options.event':'default'},false), /new Options\(@event: Mode\.@default\)/);
});
