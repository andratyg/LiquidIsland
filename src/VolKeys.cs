using System;

namespace Tyg
{
    // Volume keys turn the speaker through Tyg: its HUD shows, the Windows pop-up does not
    partial class Island
    {
        const uint VkMute = 0xAD, VkDown = 0xAE, VkUp = 0xAF;

        KeyThread volKeys;

        bool VolumeKeysOn { get { return settings.GetBool("keys.volume", true); } }

        public void ApplyVolumeKeys()
        {
            if (VolumeKeysOn && volKeys == null)
            {
                // Some laptops send these keys through a vendor tool, injected
                volKeys = new KeyThread("volume keys", OnVolumeKey, true);
                volKeys.Start();
            }
            else if (!VolumeKeysOn) StopVolumeKeys();
        }

        void StopVolumeKeys()
        {
            if (volKeys == null) return;
            volKeys.Stop();
            volKeys = null;
        }

        // +1 louder, -1 softer, 0 mute; null for any other key
        public static int? VolumeKeyStep(uint vk)
        {
            if (vk == VkUp) return 1;
            if (vk == VkDown) return -1;
            if (vk == VkMute) return 0;
            return null;
        }

        // Windows keeps the key, and its pop-up, when Tyg could not show the change:
        // no speaker to turn, or the island out of sight
        public static bool TakesVolumeKey(uint vk, bool ready, bool islandShown)
        {
            return VolumeKeyStep(vk).HasValue && ready && islandShown;
        }

        // Hook thread: decide at once, the turning happens on the audio thread
        bool OnVolumeKey(uint vk, bool up)
        {
            if (!TakesVolumeKey(vk, volume.Ready, !fullscreen && !hiddenByUser)) return false;
            // Held keys repeat their key down; the key up only needs to stay away from Windows
            if (!up) volume.Step(VolumeKeyStep(vk).Value);
            return true;
        }
    }
}
