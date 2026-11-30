using System;
using System.Diagnostics.CodeAnalysis;

namespace Intern.Internal;

internal static class ThrowHelper
{
    [DoesNotReturn]
    public static void ThrowArgumentNull(string paramName) => throw new ArgumentNullException(paramName);

    [DoesNotReturn]
    public static void ThrowIncompatibleComparer() =>
        throw new InvalidOperationException("The interner's comparer does not implement IAlternateEqualityComparer<TAlternate, T> for the requested alternate key type.");

    [DoesNotReturn]
    public static void ThrowCreatedNull() =>
        throw new InvalidOperationException("The alternate comparer created a null value.");
}
