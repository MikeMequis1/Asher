using System;
using System.Globalization;

namespace Asher.Patching.RichPresence
{
    /// <summary>Localized presence labels. Kept separate from the Discord adapter.</summary>
    internal sealed class PresenceText
    {
        private readonly string _language;
        private readonly CultureInfo _culture;

        public PresenceText(string? language)
        {
            _language = Normalize(language);
            _culture = CultureInfo.GetCultureInfo(_language);
        }

        public string Starting => Get("Starting Dust", "Iniciando Dust", "Iniciando Dust");
        public string MainMenu => Get("In the main menu", "No menu principal", "En el menú principal");
        public string Playing => Get("Exploring Dust", "Explorando Dust", "Explorando Dust");
        public string Menu => Get("In a menu", "Em um menu", "En un menú");
        public string WorldMap => Get("Viewing the world map", "Consultando o mapa-múndi", "Consultando el mapa del mundo");
        public string Inventory => Get("Managing inventory", "Gerenciando inventário", "Gestionando el inventario");
        public string Dialogue => Get("In conversation", "Em diálogo", "En conversación");
        public string Quitting => Get("Closing Dust", "Encerrando Dust", "Cerrando Dust");
        public string ExtraContent => Get("Viewing extra content", "Vendo conteúdo adicional", "Viendo contenido adicional");
        public string Credits => Get("Watching credits", "Assistindo aos créditos", "Viendo los créditos");
        public string Paused => Get("Paused", "Pausado", "En pausa");
        public string UnknownRegion => Get("Dust world", "Mundo de Dust", "Mundo de Dust");

        public string Level(int level) =>
            string.Format(
                _language == "pt-BR" ? "Nível {0}" : _language == "es-ES" ? "Nivel {0}" : "Level {0}",
                level);

        public string Progress(double value) =>
            value.ToString("0.#", _culture) + "%";

        public string Gold(int value) =>
            value.ToString("N0", _culture) + " " + Get("gold", "ouro", "oro");

        public string Quests(int value) =>
            value.ToString(_culture) + " " + Get("quests", "missões", "misiones");

        private string Get(string en, string pt, string es) =>
            _language == "pt-BR" ? pt : _language == "es-ES" ? es : en;

        private static string Normalize(string? language)
        {
            if (string.IsNullOrWhiteSpace(language))
                return "en-US";

            var value = language!.Trim();
            if (value.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                return "pt-BR";
            if (value.StartsWith("es", StringComparison.OrdinalIgnoreCase))
                return "es-ES";
            return "en-US";
        }
    }
}
