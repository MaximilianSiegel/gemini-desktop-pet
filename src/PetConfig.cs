using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace GeminiDesktopPet
{
    public enum PetForm
    {
        Chibi = 0,
        Normal = 1,
        Mini = 2
    }

    public class PetConfig
    {
        public string Form { get; set; }
        public double Scale { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool EnableParticles { get; set; }
        public bool MonitorActivity { get; set; }
        public bool EnableAutoPatrol { get; set; }
        public bool EnableGravity { get; set; }
        public int AnimationFps { get; set; }
        public string Model { get; set; }
        public string LastConversationId { get; set; }
        public string Language { get; set; }

        public PetConfig()
        {
            Form = "Chibi";
            Scale = 1.0;
            Left = -1;
            Top = -1;
            AlwaysOnTop = true;
            EnableParticles = true;
            MonitorActivity = true;
            EnableAutoPatrol = true;
            EnableGravity = true;
            AnimationFps = 24;
            Model = "flash";
            LastConversationId = "";
            Language = "auto";
        }

        public PetForm GetPetForm()
        {
            if (string.Equals(Form, "Normal", StringComparison.OrdinalIgnoreCase))
            {
                return PetForm.Normal;
            }
            if (string.Equals(Form, "Mini", StringComparison.OrdinalIgnoreCase))
            {
                return PetForm.Mini;
            }
            return PetForm.Chibi;
        }

        public void SetPetForm(PetForm form)
        {
            Form = form.ToString();
        }

        public static string GetConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "GeminiDesktopPet");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return Path.Combine(dir, "config.json");
        }

        public static PetConfig Load()
        {
            try
            {
                string path = GetConfigPath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    PetConfig cfg = ser.Deserialize<PetConfig>(json);
                    if (cfg != null)
                    {
                        if (cfg.Scale < 0.6 || cfg.Scale > 1.8) cfg.Scale = 1.0;
                        if (cfg.AnimationFps < 8 || cfg.AnimationFps > 60) cfg.AnimationFps = 24;
                        if (string.IsNullOrEmpty(cfg.Model)) cfg.Model = "flash";
                        cfg.Language = PetI18n.NormalizeSetting(cfg.Language);
                        return cfg;
                    }
                }
            }
            catch
            {
                // Ignore corrupt config and fall back to defaults
            }
            return new PetConfig();
        }

        public void Save()
        {
            try
            {
                string path = GetConfigPath();
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                File.WriteAllText(path, json);
            }
            catch
            {
                // Best-effort persistence
            }
        }
    }
}
