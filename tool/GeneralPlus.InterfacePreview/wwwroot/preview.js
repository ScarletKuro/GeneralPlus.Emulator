// SPDX-License-Identifier: GPL-2.0-or-later
// Draws the game's picture, or a test picture when there is none, and returns its size.
export async function show(canvasId, picture) {
    const canvas = document.getElementById(canvasId);
    const context = canvas.getContext('2d');
    if (picture) {
        const image = new Image();
        image.src = picture;
        await image.decode();
        canvas.width = image.naturalWidth;
        canvas.height = image.naturalHeight;
        context.drawImage(image, 0, 0);
        return [canvas.width, canvas.height];
    }
    canvas.width = 320;
    canvas.height = 240;
    context.fillStyle = '#35507a';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.strokeStyle = '#a8c4f0';
    context.strokeRect(4.5, 4.5, canvas.width - 9, canvas.height - 9);
    context.fillStyle = '#e8edf7';
    context.font = '20px sans-serif';
    context.textAlign = 'center';
    context.fillText('Game picture', canvas.width / 2, canvas.height / 2 + 7);
    return [canvas.width, canvas.height];
}
