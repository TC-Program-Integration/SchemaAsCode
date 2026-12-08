using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Text;
using System.Text.RegularExpressions;

namespace SchemaAsCode.AppCode
{
    /// <summary>
    /// Errors as text to copy: the message, the error codes found in it, and the inner errors
    /// </summary>
    public static class ErrorReport
    {
        // Power Automate puts its codes in the message Dataverse returns, for example:
        // status code "BadRequest" and details "{"error":{"code":"InvalidOpenApiFlow",... with code 'InvalidRequestContent'
        private static readonly Regex[] CodePatterns =
        {
            new Regex(@"status code ""([A-Za-z0-9_.]+)"""),
            new Regex(@"\\?""code\\?""\s*:\s*\\?""([A-Za-z0-9_.]+)"),
            new Regex(@"with code '([A-Za-z0-9_.]+)'")
        };

        /// <summary>
        /// The error codes of an error: Dataverse codes (0x...) first, then the codes named in the messages
        /// </summary>
        public static List<string> Codes(Exception error)
        {
            var codes = new List<string>();
            var messages = new List<string>();
            for (var e = error; e != null; e = e.InnerException)
            {
                messages.Add(e.Message);
                if (e is FaultException<OrganizationServiceFault> fault)
                {
                    for (var f = fault.Detail; f != null; f = f.InnerFault)
                    {
                        if (f.ErrorCode != 0) codes.Add($"0x{f.ErrorCode:X8}");
                        messages.Add(f.Message);
                    }
                }
            }

            foreach (var message in messages.Where(m => !string.IsNullOrEmpty(m)))
            {
                foreach (var pattern in CodePatterns)
                {
                    codes.AddRange(pattern.Matches(message).Cast<Match>().Select(m => m.Groups[1].Value));
                }
            }

            return codes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// The whole error as text, to paste in a ticket or a chat
        /// </summary>
        public static string Build(string what, Exception error, string environment, DateTime? now = null)
        {
            var text = new StringBuilder();
            text.AppendLine(what);
            text.AppendLine($"When:        {now ?? DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            if (!string.IsNullOrEmpty(environment)) text.AppendLine($"Environment: {environment}");
            if (error == null) return text.ToString();

            var codes = Codes(error);
            if (codes.Count > 0) text.AppendLine($"Codes:       {string.Join(", ", codes)}");
            text.AppendLine();
            text.AppendLine(error.Message);
            text.AppendLine();
            text.AppendLine("Details:");
            text.AppendLine(Describe(error));
            return text.ToString();
        }

        /// <summary>
        /// An error with its type, Dataverse error code and inner errors, on one line
        /// </summary>
        public static string Describe(Exception error)
        {
            var parts = new List<string>();
            for (var e = error; e != null; e = e.InnerException)
            {
                var code = e is FaultException<OrganizationServiceFault> fault && fault.Detail != null ? $" (code 0x{fault.Detail.ErrorCode:X8})" : string.Empty;
                parts.Add($"{e.GetType().Name}{code}: {e.Message}");
            }

            return string.Join(" <- ", parts);
        }

        /// <summary>
        /// The message of an error followed by its codes, for one line of a results list
        /// </summary>
        public static string OneLine(Exception error)
        {
            var codes = Codes(error);
            return codes.Count == 0 ? error.Message : $"{error.Message} [{string.Join(", ", codes)}]";
        }
    }
}
