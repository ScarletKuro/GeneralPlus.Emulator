// SPDX-License-Identifier: GPL-2.0-or-later
// What audit-interface.mjs shows apart from the devices: opening a ROM, and choosing, importing and
// removing device profiles. The files are made up here and given to the page's own file buttons.

/** The entry beside the devices. */
export const opening = { id: 'opening', name: 'Opening a ROM and device profiles', family: 'every device', picture: false };

// A game for the chip with the most devices, and a file that is no game.
const unknownGame = `(() => {
    const rom = new Uint8Array(0x100000);
    rom.set(new TextEncoder().encode('GP-SPIF-HEADER--0123456789abcdef'));
    return rom;
})()`;
const noGame = 'new Uint8Array(0x100000)';
const profile = JSON.stringify({ id: 'mine', name: 'My own device', buttons: { A: [{ port: 'B', bit: 0, activeLow: true }] } });
const device = '/?profile=chiikawa';

const give = (button, name, contents) => `(() => {
    const input = document.querySelector('input[type=file][aria-label="${button}"]:enabled');
    if (!input) { return false; }
    const files = new DataTransfer();
    files.items.add(new File([${contents}], ${JSON.stringify(name)}));
    input.files = files.files;
    input.dispatchEvent(new Event('change', { bubbles: true }));
    return true;
})()`;
const press = selector => `(() => {
    const element = document.querySelector(${JSON.stringify(selector)});
    element?.click();
    return !!element;
})()`;
const search = text => `(() => {
    const field = document.querySelector('.profile-search');
    field.value = ${JSON.stringify(text)};
    field.dispatchEvent(new Event('input', { bubbles: true }));
    return true;
})()`;
const shows = selector => `!!document.querySelector(${JSON.stringify(selector)})?.checkVisibility()`;
const importProfile = give('Import a device profile', 'mine.json', JSON.stringify(profile));
// The device's name is not in a toolbar that is folded away; its button works all the same.
const choose = press('.profile-trigger');

/**
 * The states in the order they are reached: `page` loads that address first, `steps` are expressions
 * that are repeated until they are true.
 */
export const openingStates = [
    { id: 'start', label: 'start', page: '/', steps: [] },
    { id: 'device', label: 'unknown ROM: which device', dialog: true, steps: [give('Open ROM file', 'game.bin', unknownGame), shows('#profile-dialog')] },
    { id: 'device-end', label: 'unknown ROM: end of the list', dialog: true,
        steps: ['(() => { const list = document.querySelector(".profile-list"); list.scrollTop = list.scrollHeight; return list.scrollTop > 0; })()'] },
    { id: 'device-none', label: 'unknown ROM: nothing found', dialog: true, steps: [search('no such device'), shows('.profile-none')] },
    { id: 'device-refused', label: 'unknown ROM: import refused', dialog: true,
        steps: [search(''), give('Import a device profile', 'broken.json', '"{}"'), shows('.profile-error')] },
    { id: 'device-imported', label: 'unknown ROM: profile imported', dialog: true, steps: [importProfile, shows('.profile-row .profile-tag')] },
    { id: 'not-opened', label: 'ROM did not open', page: '/', steps: [give('Open ROM file', 'game.bin', noGame), shows('.import-profile')] },
    { id: 'profile', label: 'change the profile', page: device, dialog: true, steps: [choose, shows('#profile-dialog')] },
    { id: 'profile-restart', label: 'change the profile: restarts the device', dialog: true,
        steps: [press('.profile-row input:enabled:not(:checked)'), shows('.profile-change-hint')] },
    { id: 'profile-imported', label: 'change the profile: imported', dialog: true, steps: [importProfile, shows('.profile-row .profile-tag')] },
    { id: 'profile-remove', label: 'change the profile: remove the imported one', dialog: true,
        steps: [press('.profile-remove.icon-action'), shows('.profile-remove:not(.icon-action)')] }
];
