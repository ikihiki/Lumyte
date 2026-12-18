import { loadRuntime } from '../preview-runtime.js';
import { mount } from './preview.js';

mount(document, globalThis, new URLSearchParams(location.search), loadRuntime);
