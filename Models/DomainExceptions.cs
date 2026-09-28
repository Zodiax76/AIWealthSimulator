namespace AIWealthSimulator.Models;

/// <summary>A rule was broken (for example redeeming more than is held). The message is written for the user.</summary>
public class BusinessRuleException(string message) : Exception(message);

/// <summary>A value that must be unique already exists (an email or a PAN). The message is written for the user.</summary>
public sealed class DuplicateValueException(string message) : BusinessRuleException(message);

/// <summary>Someone else changed the record first (for example another admin moved the status). Reload and try again.</summary>
public sealed class ConcurrencyException(string message) : BusinessRuleException(message);
