using System;
using System.Linq;
using Meryel.Serilog;
using Meryel.Serilog.Core;
using Meryel.Serilog.Events;


#pragma warning disable IDE0005
using Serilog = Meryel.Serilog;
#pragma warning restore IDE0005


#nullable enable


namespace Meryel.UnityCodeAssist.Editor.Logger
{
    public class UnityOutputWindowSink : ILogEventSink
    {
        private readonly IFormatProvider? _formatProvider;

        public UnityOutputWindowSink(IFormatProvider? formatProvider)
        {
            _formatProvider = formatProvider;
        }

        public void Emit(LogEvent? logEvent)
        {
            if (logEvent == null)
                return;

            var message = logEvent.RenderMessage(_formatProvider, false);

            switch (logEvent.Level)
            {
                case LogEventLevel.Information:
                    UnityEngine.Debug.Log(message);
                    break;
                case LogEventLevel.Warning:
                    UnityEngine.Debug.LogWarning(message);
                    break;
                case LogEventLevel.Error:
                case LogEventLevel.Fatal:
                    UnityEngine.Debug.LogError(message);
                    break;
                default:
                    break;
            }
        }

        public void Dispose()
        {
        }
    }

}