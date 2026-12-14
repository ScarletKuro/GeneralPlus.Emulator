// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly ToolStripMenuItem _cardMenu = new("Expansion card");
    private readonly CardLibrary _cards = new CardFileStorage(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeneralPlus.Emulator", "cards")).CreateLibrary();

    private void InitializeCardMenu(MenuStrip menu)
    {
        menu.Items.Add(_cardMenu);
        _cardMenu.DropDownOpening += (_, _) =>
        {
            try
            {
                RefreshCardMenu();
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                _cardMenu.DropDownItems.Clear();
                _cardMenu.DropDownItems.Add(new ToolStripMenuItem(exception.Message) { Enabled = false });
            }
        };
    }

    private void UpdateCardMenuAvailability()
    {
        _cardMenu.Visible = _started && _controls.Definition.CardSlot is not null;
        _cardMenu.Text = _controls.Definition.CardSlot?.Name ?? "Expansion card";
    }

    private void RefreshCardMenu()
    {
        _cardMenu.DropDownItems.Clear();
        if (!_started || _controls.Definition.CardSlot is null)
        {
            return;
        }
        CardSlotState state;
        lock (_emulation.Gate)
        {
            state = _cards.ExecuteAsync(Machine, _controls.Definition.CardSlot, new CardCommand(CardOperation.List)).GetAwaiter().GetResult();
        }
        var current = new ToolStripMenuItem(state.InsertedName ?? "No card inserted") { Enabled = false };
        var import = new ToolStripMenuItem(state.InsertedHash is null ? "Insert card…" : "Replace card…");
        import.Click += (_, _) => WithPausedSelection(() =>
        {
            using var dialog = new OpenFileDialog { Title = "Insert card", Filter = "Card images (*.bin)|*.bin|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                if (new FileInfo(dialog.FileName).Length > CardImage.MaximumSize)
                {
                    throw new InvalidDataException("The card image is too large.");
                }
                ExecuteCard(new CardCommand(CardOperation.Import, Path.GetFileName(dialog.FileName), Image: File.ReadAllBytes(dialog.FileName)));
            }
        });
        var eject = new ToolStripMenuItem("Eject") { Enabled = state.InsertedHash is not null };
        eject.Click += (_, _) => WithPausedSelection(() => ExecuteCard(new CardCommand(CardOperation.Eject)));
        _cardMenu.DropDownItems.AddRange([current, import, eject]);
        if (state.Cards.Length > 0)
        {
            _cardMenu.DropDownItems.Add(new ToolStripSeparator());
        }
        foreach (CardInfo card in state.Cards)
        {
            var item = new ToolStripMenuItem(card.Name) { Checked = card.Hash == state.InsertedHash };
            item.Click += (_, _) => WithPausedSelection(() => ExecuteCard(new CardCommand(CardOperation.Insert, Hash: card.Hash)));
            _cardMenu.DropDownItems.Add(item);
        }
    }

    private void ExecuteCard(CardCommand command)
    {
        CardSlotProfile slot = _controls.Definition.CardSlot ?? throw new InvalidDataException("This device has no card slot.");
        lock (_emulation.Gate)
        {
            _cards.ExecuteAsync(Machine, slot, command).GetAwaiter().GetResult();
            SaveSessionCore();
        }
    }
}
