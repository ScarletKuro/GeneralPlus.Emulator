// SPDX-License-Identifier: GPL-2.0-or-later
// Keyboard movement within a group of choices (role=radiogroup). A group is one Tab stop;
// the arrows, Home and End move inside it as the choices are laid out.
const keys = new Set(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End']);

// The nearest choice in the next row up or down, or null at the edge.
function inNextRow(choices, current, down) {
    const from = current.getBoundingClientRect();
    let nearest = null;
    let best = null;
    for (const choice of choices) {
        const to = choice.getBoundingClientRect();
        const rows = down ? to.top - from.bottom : from.top - to.bottom;
        if (rows < -1) {
            continue;
        }
        const aside = Math.abs(to.left + to.width / 2 - from.left - from.width / 2);
        if (!best || rows < best.rows - 1 || (rows < best.rows + 1 && aside < best.aside)) {
            nearest = choice;
            best = { rows, aside };
        }
    }
    return nearest;
}

function next(choices, current, code) {
    const index = choices.indexOf(current);
    switch (code) {
        case 'ArrowLeft': return choices[index - 1];
        case 'ArrowRight': return choices[index + 1];
        case 'Home': return choices[0];
        case 'End': return choices.at(-1);
        default: return inNextRow(choices, current, code === 'ArrowDown');
    }
}

/**
 * Handles a movement key inside a panel of choices, so that it does not play the game.
 * Moving also chooses, except in groups marked data-focus-only, whose choices act at once.
 * @returns {boolean} Whether the key belonged to the panel.
 */
export function moveChoice(event, down) {
    // A key held since before the panel had the focus still releases.
    if (!down || !keys.has(event.code) || !event.target.closest?.('.accessory-panel, .card-dialog')) {
        return false;
    }
    const group = event.target.closest('[role=radiogroup]');
    if (!group) {
        return !event.target.matches('input, select');
    }
    event.preventDefault();
    const choice = next([...group.querySelectorAll('[role=radio]')], event.target.closest('[role=radio]'), event.code);
    if (choice) {
        choice.focus();
        if (!group.hasAttribute('data-focus-only')) {
            choice.click();
        }
    }
    return true;
}
