using System.Collections.Generic;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        // The lab draws several simulated apps on one canvas. A fill and a
        // foreground can have the same dark-theme hex but different light roles.
        private static readonly Dictionary<string, string> LightSceneFills = new Dictionary<string, string>
        {
            // Editor, picker, source control and notebook.
            { "#010409", "#EAF0F5" }, { "#0D1117", "#F9FBFC" }, { "#11161D", "#F4F7FA" },
            { "#121419", "#D0DAE5" }, { "#12141A", "#D0DAE5" }, { "#142B22", "#DFF1E8" },
            { "#161B22", "#FFFFFF" }, { "#182821", "#E4F2E9" }, { "#1A1D23", "#EEF3F8" },
            { "#1A6E7681", "#EAF2F8" }, { "#1F2937", "#E7EEF7" }, { "#1F6FEB", "#BBD8FA" },
            { "#234D72", "#D7E9FE" }, { "#238636", "#CBEBD6" }, { "#25191D", "#F8E5E9" },
            { "#264F78", "#BFD9F9" }, { "#284965", "#D7E9FE" }, { "#292B30", "#F1F6FA" },
            { "#292D33", "#F1F6FA" }, { "#30363D", "#C9D5E2" }, { "#303C47", "#DCEBF7" },
            { "#314044", "#E1EFE9" }, { "#351B21", "#F6DEE4" }, { "#414854", "#B8C8D8" },
            { "#535B65", "#93A5B8" }, { "#666E7681", "#D5E6F7" }, { "#6E7681", "#617386" }, { "#87919D", "#546A80" },
            { "#7D8590", "#5A6C7F" }, { "#80264F78", "#A0D5E6F7" }, { "#8063461C", "#90F2D9A1" },
            { "#B1BAC4", "#536678" }, { "#E3B341", "#AF7100" }, { "#F4A261", "#9F510F" },
            { "#F78166", "#AD4236" },

            // Terminal profiles, title bars, desktop controls and overlays.
            { "#012456", "#EEF5FC" }, { "#0C1520", "#E4EDF5" }, { "#151519", "#E1E9EE" },
            { "#171F2D", "#E1EAF2" }, { "#1B2636", "#EAF2F9" }, { "#20252B", "#E6EDF4" },
            { "#252527", "#F3F6F7" }, { "#28282C", "#EAF1F3" }, { "#282F38", "#F3F7FB" },
            { "#293D53", "#D9E8F7" }, { "#2B1028", "#FCF3F8" }, { "#2D679F", "#B8D5F3" },
            { "#2E435C", "#DBE8F7" }, { "#303034", "#E1EAEE" }, { "#306294", "#ABCDEC" },
            { "#3079AC", "#C4E0F5" }, { "#314760", "#D5E5F3" }, { "#333A49", "#ECF1F6" },
            { "#354860", "#D9E6F3" }, { "#35629B", "#B8D8FF" }, { "#36506D", "#D9E7F6" },
            { "#372039", "#F2E5F0" }, { "#385677", "#D7E9FF" }, { "#393B3F", "#DAE5E9" },
            { "#3C4455", "#D8E5F1" }, { "#41404D", "#D6E0EA" }, { "#44556B", "#C6D8EC" },
            { "#474A4E", "#CFDFE5" }, { "#495062", "#D1DFED" }, { "#4F485E", "#E3DBEC" },
            { "#5E768A", "#9CB4C9" }, { "#8C77A3", "#C1ABD9" }, { "#D75636", "#F3C9C1" },
            { "#566272", "#C7D3DF" }, { "#A9BACB", "#60758A" },
            { "#DB1A2735", "#F5EEF4FA" }, { "#E61A2735", "#F8E8F1F8" }, { "#E819171F", "#F1E4EBF1" },
            { "#EF17202B", "#F5EBF3FB" }, { "#F4181B23", "#FAEDF4F9" }, { "#F4252530", "#FAEDF4F9" },

            // Browser tabs, panels, address field, menu and tools.
            { "#16171A", "#D1DAE6" }, { "#202020", "#F9FBFD" }, { "#20211F", "#F9FBFD" },
            { "#212225", "#F9FBFD" }, { "#222326", "#EFF4F8" }, { "#242427", "#F6F8FC" },
            { "#252629", "#EDF2F8" }, { "#272727", "#F4F7FA" }, { "#27282B", "#F0F5FA" },
            { "#282828", "#E5EBF3" }, { "#292929", "#EDF2F7" }, { "#292B28", "#E5EBF3" },
            { "#2D2E31", "#E9EFF7" }, { "#303134", "#E9EFF7" }, { "#32332F", "#EAF0F7" },
            { "#384962", "#D5E5FC" }, { "#3B3C40", "#DDE6F1" }, { "#3C3D41", "#DCE6F1" },
            { "#3D3D3D", "#CEDBEC" }, { "#415C84", "#C5DBFC" }, { "#41536D", "#CCE0FA" },
            { "#4C5159", "#BDCDD9" }, { "#515357", "#BAC9DA" }, { "#646464", "#B9C8D7" },
            { "#686868", "#B8C7D6" }, { "#3078D2", "#B8D6FA" }, { "#0067B8", "#BADDF9" },
            { "#137AB3", "#C8E6F6" }, { "#1A5EA9", "#C4DDF7" }
        };

        private static readonly Dictionary<string, string> LightSceneInks = new Dictionary<string, string>
        {
            { "#FFFFFF", "#203344" }, { "#F6F1FF", "#2B3B4D" }, { "#E4EBF5", "#243345" },
            { "#E7EFFB", "#28425B" }, { "#E4DCE6", "#412D40" }, { "#E9EFF6", "#243A4B" },
            { "#BCD0EE", "#435D78" }, { "#C9B3C5", "#6B5168" }, { "#F1C77C", "#774810" },
            { "#A9BACB", "#4A6076" },
            { "#EEF1F8", "#203447" }, { "#EEEEF3", "#283B4C" }, { "#F4F1F5", "#263849" },
            { "#F7E9F4", "#2B3D51" }, { "#CBA9C3", "#495C75" }, { "#C8D3DE", "#425B71" },
            { "#B4BFCD", "#4E6277" }, { "#C0C4CD", "#4E6277" }, { "#B9C3D2", "#52667C" },
            { "#C6C6CE", "#52667C" }, { "#BEC9DA", "#52667B" }, { "#BFD0DF", "#445A71" },
            { "#C7D9E7", "#38546E" }, { "#CFD9E7", "#38546E" }, { "#D1DCEB", "#38546E" },
            { "#CCCCD4", "#495E74" }, { "#EEEEF0", "#243847" }, { "#E5E5E8", "#304959" },
            { "#EAE5F0", "#34495D" }, { "#EDF2F8", "#223749" }, { "#F3CC73", "#815000" },
            { "#BBD1EA", "#4C6681" }, { "#DCEAFE", "#395878" }, { "#EDF7FF", "#1F3F5D" },
            { "#EFF7FF", "#24405C" }, { "#EFF8FF", "#24405C" }, { "#F0F8FF", "#24405C" },
            { "#F4F9FF", "#1F3D59" }, { "#E6EDF3", "#23374C" }, { "#7D8590", "#526579" },
            { "#6E7681", "#617386" }, { "#87919D", "#546A80" }, { "#F78166", "#AD4236" }, { "#7EE787", "#24683B" },
            { "#D29922", "#8C5A04" }, { "#FF7B72", "#A52537" }, { "#A5D6FF", "#146291" },
            { "#8B949E", "#5B6A7B" }, { "#79C0FF", "#225FA0" }, { "#D2A8FF", "#6936A5" },
            { "#FFA657", "#94520D" }, { "#9DA7B3", "#51647A" }, { "#FF9B92", "#AA3044" },
            { "#C2C8D0", "#4C6078" }, { "#F3F4F6", "#2C4157" }, { "#EEEEEE", "#263B4B" },
            { "#F3F3F3", "#263B4B" }, { "#F5F5F5", "#263B4B" }, { "#9A9A9A", "#586B7D" },
            { "#BCBCBC", "#4D6073" }, { "#BCBCBE", "#4D6073" }, { "#BDC1C6", "#4D6073" },
            { "#C4C7C5", "#4D6073" }, { "#B7BABC", "#4D6073" }, { "#B8BABC", "#4D6073" },
            { "#DEDEDC", "#334A65" }, { "#E2E2E2", "#334A65" }, { "#E7E7E7", "#334A65" },
            { "#F2F2F2", "#293E53" }, { "#A7C6FA", "#27629C" }, { "#F3F0F6", "#373954" }
        };

        private static Brush SceneFill(string color)
        {
            string light;
            return Ui.Brush(LivePalette.IsLight && LightSceneFills.TryGetValue(color, out light) ? light : color);
        }

        private static Brush SceneInk(string color)
        {
            string light;
            return Ui.Brush(LivePalette.IsLight && LightSceneInks.TryGetValue(color, out light) ? light : color);
        }
    }
}
