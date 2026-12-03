namespace Assetly.Dominio.Preferencias;

// shortcut: o app só tem o tema escuro; o valor ainda é lido e gravado no banco. Remover junto com a coluna "tema" numa migração.
public enum TemaVisual
{
    Escuro,
    Claro
}
