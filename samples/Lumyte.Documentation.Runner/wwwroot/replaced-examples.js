// Both the standalone runner and article bookmarks use these fixed, local destinations.
export function replacementFor(key) {
    const basic = /^features\/ui\/components\/(button|switch|slider|check-box)\.md#look-basic$/.exec(key);
    if (basic) return '/guides/ui/components/' + basic[1] + '/#playground';
    switch (key) {
        case 'features/ui/components/slider.md#look-vertical':
        case 'features/ui/components/slider.md#steps':
        case 'features/ui/numeric.md#steps':
            return '/guides/ui/components/slider/#playground';
        case 'features/ui/tutorial/navigation.md#settings-navigation':
        case 'features/ui/tutorial/launch.md#settings-launch':
            return '/guides/ui/tutorial/#example-settings-tour';
        default:
            return null;
    }
}
