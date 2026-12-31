using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace UnturnedMapMergeTool.Unturned
{
    /// <summary>
    /// Text format used by the Level.hierarchy file. A value is a string, a <see cref="KeyValueTable"/> or a list of values.
    /// Strings are kept exactly as they are in the file, so everything the tool doesn't modify is written back unchanged.
    /// </summary>
    public class KeyValueTable
    {
        // A list instead of a dictionary to keep the order of keys
        private readonly List<KeyValuePair<string, object>> values = new();

        public object this[string key]
        {
            get => values.FirstOrDefault(x => x.Key == key).Value;
            set
            {
                int index = values.FindIndex(x => x.Key == key);
                KeyValuePair<string, object> pair = new(key, value);
                if (index >= 0)
                {
                    values[index] = pair;
                }
                else
                {
                    values.Add(pair);
                }
            }
        }

        public string GetString(string key) => this[key] as string;
        public KeyValueTable GetTable(string key) => this[key] as KeyValueTable;
        public List<object> GetList(string key) => this[key] as List<object> ?? new List<object>();

        public static KeyValueTable FromFile(string fileNamePath)
        {
            using StreamReader reader = new(fileNamePath);
            return ReadTable(reader);
        }

        public void SaveToFile(string fileNamePath)
        {
            using StreamWriter writer = new(fileNamePath);
            WriteContent(writer, 0);
        }

        private static KeyValueTable ReadTable(TextReader reader)
        {
            KeyValueTable table = new();
            string key = null;

            for (int c = reader.Read(); c != -1 && c != '}'; c = reader.Read())
            {
                if (c == '"' && key == null)
                {
                    key = ReadString(reader);
                }
                else if (c == '"' || c == '{' || c == '[')
                {
                    table[key ?? throw new InvalidDataException("Value without a key")] = ReadValue(reader, (char)c);
                    key = null;
                }
            }

            return table;
        }

        private static List<object> ReadList(TextReader reader)
        {
            List<object> list = new();

            for (int c = reader.Read(); c != -1 && c != ']'; c = reader.Read())
            {
                if (c == '"' || c == '{' || c == '[')
                {
                    list.Add(ReadValue(reader, (char)c));
                }
            }

            return list;
        }

        private static object ReadValue(TextReader reader, char start)
        {
            return start switch
            {
                '"' => ReadString(reader),
                '{' => ReadTable(reader),
                _ => ReadList(reader)
            };
        }

        private static string ReadString(TextReader reader)
        {
            StringBuilder builder = new();

            for (int c = reader.Read(); c != -1 && c != '"'; c = reader.Read())
            {
                builder.Append((char)c);
                if (c == '\\')
                {
                    // Escaped character, it can be a quote
                    int escaped = reader.Read();
                    if (escaped != -1)
                    {
                        builder.Append((char)escaped);
                    }
                }
            }

            return builder.ToString();
        }

        private void WriteContent(TextWriter writer, int indentation)
        {
            foreach (KeyValuePair<string, object> pair in values)
            {
                writer.Write($"{new string('\t', indentation)}\"{pair.Key}\"");
                if (pair.Value is string value)
                {
                    writer.WriteLine($" \"{value}\"");
                }
                else
                {
                    writer.WriteLine();
                    WriteValue(writer, pair.Value, indentation);
                }
            }
        }

        private static void WriteValue(TextWriter writer, object value, int indentation)
        {
            string indents = new('\t', indentation);

            if (value is KeyValueTable table)
            {
                writer.WriteLine(indents + "{");
                table.WriteContent(writer, indentation + 1);
                writer.WriteLine(indents + "}");
            }
            else if (value is List<object> list)
            {
                writer.WriteLine(indents + "[");
                foreach (object item in list)
                {
                    WriteValue(writer, item, indentation + 1);
                }
                writer.WriteLine(indents + "]");
            }
            else
            {
                writer.WriteLine($"{indents}\"{value}\"");
            }
        }
    }
}
