namespace FinSight.SharedKernel.Configuration;

public sealed class SettingsException(string message, Exception? inner = null) : Exception(message, inner);
