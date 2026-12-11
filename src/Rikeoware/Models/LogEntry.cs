using System;
using Rikeoware.Services;

namespace Rikeoware.Models;

public sealed record LogEntry(DateTime Timestamp, string Level, string Message)
{
    public string Display => $"{Timestamp:HH:mm:ss}  [{LocalizationService.TranslateLevel(Level)}]  {LocalizationService.TranslateLog(Message)}";
    public string RawDisplay => $"{Timestamp:HH:mm:ss}  [{Level}]  {Message}";
}
