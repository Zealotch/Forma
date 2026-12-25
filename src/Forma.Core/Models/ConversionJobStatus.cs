namespace Forma.Core.Models;

/// <summary>Status siklus hidup pekerjaan konversi.</summary>
public enum ConversionJobStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Cancelled
}
