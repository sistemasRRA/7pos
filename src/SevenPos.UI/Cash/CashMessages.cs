using SevenPos.Core.Cash;

namespace SevenPos.UI.Cash;

/// <summary>What the Caja screens say for each ShiftError.</summary>
public static class CashMessages
{
    public static string Error(ShiftError error) => error switch
    {
        ShiftError.NotAllowed => "Tu usuario no puede manejar la caja.",
        ShiftError.InvalidAmount => "Escribe una cantidad mayor que cero.",
        ShiftError.ShiftAlreadyOpen => "Alguien más ya abrió la caja de esta sucursal.",
        ShiftError.NoOpenShift => "La caja ya está cerrada.",
        ShiftError.ReasonRequired => "Escribe el motivo del retiro.",
        ShiftError.NotEnoughCash => "Es más que el efectivo que debe haber en la caja.",
        ShiftError.InvalidCount => "Revisa el conteo: cantidades de 0 en adelante, con centavos como máximo.",
        ShiftError.CountRequired => "Guarda el conteo de efectivo antes de cerrar la caja.",
        _ => "No se pudo guardar.",
    };
}
