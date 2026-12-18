import assert from 'node:assert/strict';
import test from 'node:test';
import { snippet } from '../Lumyte.Documentation.Site/Assets/playground-values.js';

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
    assert.equal(snippet(story, values, false), 'LineChart(\n    viewport: initial)');
    const code = snippet(story, {...values,navigation:'true','navigation.panAxes':'X'}, false);
    assert.match(code, /navigation: new ChartNavigation\(panAxes: ChartNavigationAxes.X, zoomAxes: ChartNavigationAxes.Both, zoomSensitivity: 0.0025\)/);
    assert.ok(!code.includes('navigation.panAxes:'));
});
test('scalar child edits survive disabling and re-enabling an optional settings group', () => {
    const state = {...values,navigation:'true','navigation.zoomSensitivity':'0.004'};
    assert.match(snippet(story,state,true), /zoomSensitivity: 0.004/);
    state.navigation = null;
    assert.ok(!snippet(story,state,true).includes('ChartNavigation'));
    state.navigation = 'true';
    assert.match(snippet(story,state,true), /zoomSensitivity: 0.004/);
});

test('constructor argument and enum member keywords are escaped in copied C#', () => {
    const reserved = {Source:'Example(__LUMYTE_ARGS__)',Component:'Example(__LUMYTE_ARGS__)',Fixed:[],Fields:[
        {Name:'options',Type:'Options?',Kind:'object',Nullable:true,Default:null,Choices:['event']},
        {Name:'options.event',Type:'Mode',Kind:'enum',Choices:['default']},
    ]};
    assert.match(snippet(reserved,{options:'true','options.event':'default'},false), /new Options\(@event: Mode\.@default\)/);
});

test('drawing-owned fields remain source substitutions rather than UI component arguments', () => {
    const drawing = {Source:'canvas.Fill(__LUMYTE_tint__);',Component:'canvas.Fill(__LUMYTE_tint__);',Fixed:[],Fields:[
        {Name:'tint',Type:'SRgba<float>',Owner:'Drawing',Kind:'color',Default:'0,0,0,1'},
    ]};
    assert.equal(snippet(drawing,{tint:'0.2,0.4,0.8,1'},false),'canvas.Fill(new SRgba<float>(0.2f, 0.4f, 0.8f, 1f));');
});

test('story colors in fixed typed styles generate real C# properties, not removed arguments', () => {
    const typed = {
        Source:'Slider(__LUMYTE_ARGS__)', Component:'Slider(__LUMYTE_ARGS__)',
        Fixed:['style: new SliderStyle { ThumbColor = __LUMYTE_accentColor__ }'],
        Fields:[{Name:'accentColor',Type:'SRgba<float>',Owner:'Story',Kind:'color',Default:null,Initial:'0,0,0,1'}],
    };
    const code = snippet(typed, {accentColor:'0.17,0.39,0.79,1'}, false);
    assert.match(code, /style: new SliderStyle \{ ThumbColor = new SRgba<float>\(0.17f, 0.39f, 0.79f, 1f\) \}/);
    assert.ok(!code.includes('accentColor:'));
    assert.ok(!code.includes('thumbColor:'));
    assert.ok(!code.includes('__LUMYTE_'));
    assert.ok(!code.includes('Story.Color'));
});
