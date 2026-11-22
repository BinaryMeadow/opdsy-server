using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Opdsy.Server.Admin.Voices.Speech;

internal sealed class StatefulModel : IDisposable
{
    private const string StatePrefix = "state_";
    private const string OutputStatePrefix = "out_state_";

    private readonly InferenceSession _session;
    private readonly string[] _stateNames;
    private readonly string[] _outputNames;
    private readonly OrtValue[] _initial;
    private readonly HashSet<OrtValue> _retained = new(ReferenceEqualityComparer.Instance);
    private OrtValue[] _current;

    public StatefulModel(InferenceSession session)
    {
        _session = session;
        _stateNames = [.. session.InputMetadata.Keys.Where(name => name.StartsWith(StatePrefix, StringComparison.Ordinal))];
        _outputNames = [.. session.OutputMetadata.Keys];
        _initial = [.. _stateNames.Select(name => Zeros(session.InputMetadata[name]))];
        foreach (var value in _initial)
        {
            _retained.Add(value);
        }

        _current = _initial;
    }

    public void Reset() => Replace(_initial);

    public OrtValue[] Snapshot()
    {
        foreach (var value in _current)
        {
            _retained.Add(value);
        }

        return _current;
    }

    public void Restore(OrtValue[] snapshot) => Replace(snapshot);

    public void Release(OrtValue[] snapshot)
    {
        foreach (var value in snapshot)
        {
            if (_retained.Remove(value) && Array.IndexOf(_current, value) < 0)
            {
                value.Dispose();
            }
        }
    }

    public Dictionary<string, OrtValue> Run(RunOptions options, IReadOnlyDictionary<string, OrtValue> inputs)
    {
        var names = new List<string>(inputs.Keys);
        var values = new List<OrtValue>(inputs.Values);
        for (var i = 0; i < _stateNames.Length; i++)
        {
            names.Add(_stateNames[i]);
            values.Add(_current[i]);
        }

        var outputs = _session.Run(options, names, values, _outputNames);
        var next = new OrtValue[_stateNames.Length];
        var result = new Dictionary<string, OrtValue>(StringComparer.Ordinal);
        var index = 0;
        foreach (var name in _outputNames)
        {
            var value = outputs[index++];
            if (name.StartsWith(OutputStatePrefix, StringComparison.Ordinal))
            {
                next[Array.IndexOf(_stateNames, name[4..])] = value;
            }
            else
            {
                result[name] = value;
            }
        }

        Replace(next);
        return result;
    }

    public void Dispose()
    {
        Replace([]);
        foreach (var value in _retained)
        {
            value.Dispose();
        }

        _retained.Clear();
    }

    private void Replace(OrtValue[] next)
    {
        foreach (var value in _current)
        {
            if (!_retained.Contains(value) && Array.IndexOf(next, value) < 0)
            {
                value.Dispose();
            }
        }

        _current = next;
    }

    private static OrtValue Zeros(NodeMetadata metadata)
    {
        long[] shape = [.. metadata.Dimensions.Select(dimension => (long)Math.Max(dimension, 0))];
        var count = (int)shape.Aggregate(1L, (total, dimension) => total * dimension);
        return metadata.ElementDataType switch
        {
            TensorElementType.Float16 => OrtValue.CreateTensorValueFromMemory(new Float16[count], shape),
            TensorElementType.Bool => OrtValue.CreateTensorValueFromMemory(new bool[count], shape),
            TensorElementType.Int64 => OrtValue.CreateTensorValueFromMemory(new long[count], shape),
            _ => OrtValue.CreateTensorValueFromMemory(new float[count], shape),
        };
    }
}
