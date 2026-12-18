export const readOnly = field => field.Kind === 'event' || field.Kind === 'readonly';
export const parts = text => text.split(',').map(Number);
export const keys = value => [...new Set(value.split(',').map(s => s.trim()).filter(Boolean))];

const quote = value => JSON.stringify(value).replace(/[\u0085\u2028\u2029]/g, c => '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0'));
const identifier = name => /^(abstract|as|base|bool|break|byte|case|catch|char|checked|class|const|continue|decimal|default|delegate|do|double|else|enum|event|explicit|extern|false|finally|fixed|float|for|foreach|goto|if|implicit|in|int|interface|internal|is|lock|long|namespace|new|null|object|operator|out|override|params|private|protected|public|readonly|ref|return|sbyte|sealed|short|sizeof|stackalloc|static|string|struct|switch|this|throw|true|try|typeof|uint|ulong|unchecked|unsafe|ushort|using|virtual|void|volatile|while)$/u.test(name) ? '@' + name : name;

function literal(field, value, story, values) {
    if (field.Kind === 'object' && value != null) {
        const args = field.Choices.map(name => {
            const child = story.Fields.find(f => f.Name === field.Name + '.' + name);
            return identifier(name) + ': ' + literal(child, values[child.Name], story, values);
        });
        return `new ${field.Type.replace('?', '')}(${args.join(', ')})`;
    }
    if (value == null) return `(${field.Type})null`;
    if (field.Kind === 'color') return `new SRgba<float>(${parts(value).map(c => `${c}f`).join(', ')})`;
    if (field.Kind === 'enum') return field.Type.replace('?', '') + '.' + identifier(value);
    if (field.Kind === 'text' || field.Kind === 'choice') return quote(value);
    if (field.Kind === 'range') return `new SliderRange(${parts(value).join(', ')})`;
    if (field.Kind === 'size') return `new Vector2(${parts(value).map(v => v + 'f').join(', ')})`;
    if (field.Kind === 'strings') return `new string[] { ${keys(value).map(quote).join(', ')} }`;
    return value + (field.Type.startsWith('float') && /[.eE]/.test(value) ? 'f' : '');
}

export function snippet(story, values, full) {
    const args = [], extras = new Map();
    for (const field of story.Fields) {
        if (readOnly(field) || field.Name.includes('.')) continue;
        const value = values[field.Name];
        const formatted = literal(field, value, story, values);
        if (field.Owner === 'Story' || field.Owner === 'Drawing') extras.set(field.Name, formatted);
        else if (field.Explicit || value !== field.Default) args.push(`${identifier(field.Name)}: ${formatted}`);
    }
    args.push(...story.Fixed.map(argument => argument.replace(/__LUMYTE_(\w+?)__/g,
        (token, name) => extras.get(name) ?? token)));
    // Substitute once; label text can itself contain tokens, quotes or HTML.
    const source = full ? story.Source : story.Component;
    return source.replace(/__LUMYTE_(\w+?)__/g, (token, name, index) => {
        if (name !== 'ARGS') return extras.get(name);
        const indent = source.slice(source.lastIndexOf('\n', index) + 1, index).match(/^ */)[0] + '    ';
        return args.length ? '\n' + indent + args.join(',\n' + indent) : '';
    });
}
