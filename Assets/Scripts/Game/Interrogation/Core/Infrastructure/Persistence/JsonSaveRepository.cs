using System;
using System.IO;
using Newtonsoft.Json;

namespace PoliceSimulation.Interrogation
{
    public class JsonSaveRepository
    {
        public bool TrySave(string filePath, InterrogationSaveRoot root, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(filePath) || root == null)
            {
                error = "Invalid save path or null save root.";
                return false;
            }

            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tmpPath = filePath + ".tmp";
                string bakPath = filePath + ".bak";
                string json = JsonConvert.SerializeObject(root, Formatting.Indented);

                File.WriteAllText(tmpPath, json);

                if (File.Exists(filePath))
                {
                    if (File.Exists(bakPath))
                        File.Delete(bakPath);
                    File.Replace(tmpPath, filePath, bakPath);
                }
                else
                {
                    File.Move(tmpPath, filePath);
                }

                return true;
            }
            catch (Exception ex)
            {
                error = $"Save failed: {ex.Message}";
                return false;
            }
        }

        public bool TryLoad(string filePath, int expectedSchemaVersion, out InterrogationSaveRoot root, out string error)
        {
            root = null;
            error = null;

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                error = "Save file does not exist.";
                return false;
            }

            try
            {
                string json = File.ReadAllText(filePath);
                root = JsonConvert.DeserializeObject<InterrogationSaveRoot>(json);
                if (root == null || root.caseState == null)
                {
                    error = "Corrupted save file (null root or caseState).";
                    return false;
                }

                if (root.schemaVersion != expectedSchemaVersion)
                {
                    error = $"Unsupported save schemaVersion {root.schemaVersion} (expected {expectedSchemaVersion}).";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = $"Load failed: {ex.Message}";
                return false;
            }
        }
    }
}
