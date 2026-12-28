using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#nullable enable

namespace RestApiCommunication.Model;

public sealed class CancellationContext : IDisposable
{
    public CancellationToken Token { get; }
    public TimeSpan? Timeout { get; }
    public bool IsTokenExplicit { get; }

    private readonly CancellationTokenSource? _timeoutCts;
    private readonly CancellationTokenSource? _linkedCts;

    public static CancellationContext FromTimeout(TimeSpan timeout)
    {
        var timeoutCts = new CancellationTokenSource(timeout);
        return new CancellationContext(timeoutCts.Token, timeout, timeoutCts, null);
    }

    private static CancellationContext FromToken(CancellationToken token) 
        => new CancellationContext(token, null);

    public CancellationContext(CancellationToken token, TimeSpan? timeout)
    {
        Timeout = timeout;
        IsTokenExplicit = token.CanBeCanceled;

        if (timeout.HasValue)
        {
            _timeoutCts = new CancellationTokenSource(timeout.Value);

            if (token.CanBeCanceled)
            {
                _linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, _timeoutCts.Token);
                Token = _linkedCts.Token;
            }
            else
            {
                Token = _timeoutCts.Token;
            }
        }
        else
        {
            Token = token;
        }
    }

    // Private internal constructor for FromTimeout
    private CancellationContext(CancellationToken token, TimeSpan? timeout, CancellationTokenSource? timeoutCts, CancellationTokenSource? linkedCts)
    {
        Token = token;
        Timeout = timeout;
        IsTokenExplicit = false;
        _timeoutCts = timeoutCts;
        _linkedCts = linkedCts;
    }

    public static CancellationContext CreateMergedCancellationContext(CancellationToken callerToken, TimeSpan? timeout)
    {
        if (timeout is null || timeout <= TimeSpan.Zero)
            return FromToken(callerToken);

        if (!callerToken.CanBeCanceled)
            return FromTimeout(timeout.Value);

        return new CancellationContext(callerToken, timeout);
    }

    public void Dispose()
    {
        _linkedCts?.Dispose();
        _timeoutCts?.Dispose();
    }
}