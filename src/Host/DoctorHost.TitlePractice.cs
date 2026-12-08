namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        internal static bool TitlePracticeAvailable()
        {
            var menu = MainMenuUIController.Instance;
            if (menu == null || !menu.isActiveAndEnabled) return false;

            // Specialization, traits, difficulty, load, options and credits use native windows.
            var windows = CustomUIManager.Instance;
            if (windows != null && windows.HasEscapeTarget()) return false;

            // The original title panels and the language dropdown use separate UI layers.
            return !(menu.welcomePanel != null && menu.welcomePanel.activeInHierarchy ||
                menu.modPanel != null && menu.modPanel.activeInHierarchy ||
                menu.darknessOverlay != null && menu.darknessOverlay.isActiveAndEnabled ||
                menu.darknessOverlay2 != null && menu.darknessOverlay2.isActiveAndEnabled ||
                menu.blackscreen != null && menu.blackscreen.isActiveAndEnabled ||
                menu.localeDropdown != null && menu.localeDropdown.IsExpanded);
        }
    }
}
