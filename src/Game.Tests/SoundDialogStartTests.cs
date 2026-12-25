using Aow.Game.Audio;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 669, O1. A sound system that the dialog starts takes the two volumes of the sliders and plays
/// the first song when music is on. The original left both volumes full and the music silent.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class SoundDialogStartTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(3, false)]
    public void AQualityAfterNoneStartsWithTheSliderVolumesAndTheMusic(int quality, bool isMusicOn)
    {
        SoundSystem? previousSound = AudioHost.SoundSystem;
        SongPlayer? previousSongs = AudioHost.SongPlayer;
        SoundSystemList? previousSystems = AudioHost.SoundSystems;
        SampleList? previousSamples = AudioHost.SampleList;
        SampleDataList? previousSampleData = AudioHost.SampleDataList;
        using Component owner = new();
        using UIContext ui = new(EngineFixture.Engine);
        try
        {
            AudioHost.SoundSystem = null;
            AudioHost.SoundSystems = [];
            NullSoundSystem.RegisterSoundSystem(NullSoundSystem.Descriptor);
            AudioHost.SampleList = [];
            AudioHost.SampleDataList = [];
            AudioHost.SongPlayer = new SongPlayer();

            // The list drops a song without a file, and the silent system opens none.
            AudioHost.SongPlayer.Songs.OnChange = null;
            _ = AudioHost.SongPlayer.Songs.Add(@"Songs\Heartwoo.it");
            _ = ui.Add(new General(ui));
            SoundDialog dialog = ui.Add(new SoundDialog(ui));
            DialogControls.Fill(dialog, owner);
            dialog.MusicVolumeSlider.Max = 127;
            dialog.EffectsVolumeSlider.Max = 127;
            dialog.MusicVolumeSlider.Position = 40;
            dialog.EffectsVolumeSlider.Position = 30;
            SoundSettings settings = dialog.Settings;
            settings.MusicEnabled = isMusicOn;
            dialog.Settings = settings;
            (CheckBox checkBox, Action<CheckBox> change) = quality switch
            {
                1 => (dialog.SoundQualityLowCheckBox, (Action<CheckBox>)dialog.SQCB2Change),
                2 => (dialog.SoundQualityMediumCheckBox, dialog.SQCB3Change),
                _ => (dialog.SoundQualityHighCheckBox, dialog.SQCB4Change),
            };
            checkBox.Checked = true;

            change(checkBox);

            SoundSystem sound = Assert.IsType<NullSoundSystem>(AudioHost.SoundSystem);
            Assert.Equal(40, sound.MusicVolume);
            Assert.Equal(30, sound.SfxVolume);
            Assert.Equal(isMusicOn, actual: sound.PlayingSong);
            Assert.Equal(isMusicOn ? 0 : -1, AudioHost.SongPlayer.CurrentIndex);
        }
        finally
        {
            AudioHost.SoundSystem = previousSound;
            AudioHost.SongPlayer = previousSongs;
            AudioHost.SoundSystems = previousSystems;
            AudioHost.SampleList = previousSamples;
            AudioHost.SampleDataList = previousSampleData;
        }
    }
}
