namespace SevenPos.Core.Invoicing;

/// <summary>
/// The SAT catalogs an invoice request needs (CFDI 4.0). The names are SAT's official ones, so
/// they stay in Spanish like the rest of the business data.
/// </summary>
public static class CfdiCatalog
{
    /// <summary>c_RegimenFiscal.</summary>
    public static readonly IReadOnlyDictionary<string, string> TaxRegimes = new Dictionary<string, string>
    {
        ["601"] = "General de Ley Personas Morales",
        ["603"] = "Personas Morales con Fines no Lucrativos",
        ["605"] = "Sueldos y Salarios e Ingresos Asimilados a Salarios",
        ["606"] = "Arrendamiento",
        ["607"] = "Régimen de Enajenación o Adquisición de Bienes",
        ["608"] = "Demás ingresos",
        ["610"] = "Residentes en el Extranjero sin Establecimiento Permanente en México",
        ["611"] = "Ingresos por Dividendos (socios y accionistas)",
        ["612"] = "Personas Físicas con Actividades Empresariales y Profesionales",
        ["614"] = "Ingresos por intereses",
        ["615"] = "Régimen de los ingresos por obtención de premios",
        ["616"] = "Sin obligaciones fiscales",
        ["620"] = "Sociedades Cooperativas de Producción que optan por diferir sus ingresos",
        ["621"] = "Incorporación Fiscal",
        ["622"] = "Actividades Agrícolas, Ganaderas, Silvícolas y Pesqueras",
        ["623"] = "Opcional para Grupos de Sociedades",
        ["624"] = "Coordinados",
        ["625"] = "Régimen de las Actividades Empresariales con ingresos a través de Plataformas Tecnológicas",
        ["626"] = "Régimen Simplificado de Confianza",
    };

    /// <summary>
    /// c_UsoCFDI, only the uses that fit a laundry service. The others (investments, personal
    /// deductions, payroll) do not apply; accounting can ask to add one.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> CfdiUses = new Dictionary<string, string>
    {
        ["G03"] = "Gastos en general",
        ["S01"] = "Sin efectos fiscales",
    };

    public const string DefaultCfdiUse = "G03";
}
