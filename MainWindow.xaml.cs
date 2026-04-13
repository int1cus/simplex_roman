using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Экзамен_МатМод_Симплекс
{
    public partial class MainWindow : Window
    {
        private const double Eps = 1e-9;
        private const int MaxIterations = 500;
        private const double BigM = 1_000_000;

        private DataTable _inputTable;
        private Result _lastResult;
        private InputData _lastInputData;

        public MainWindow()
        {
            InitializeComponent();
            ClearAll();
        }

        private void CreateTableButton_Click(object sender, RoutedEventArgs e)
        {
            if (!TryParseDimensions(out int n, out int m))
            {
                return;
            }

            CreateInputTable(n, m);
        }

        private void CalculateButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_inputTable == null)
                {
                    MessageBox.Show("Сначала создайте таблицу.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (!TryReadInputData(out InputData inputData))
                {
                    return;
                }

                _lastInputData = inputData;
                _lastResult = SolveSimplex(inputData);

                ShowResult(_lastResult, inputData.N);
                FinalTableTextBox.Text = FormatMatrix(_lastResult.FinalTable);
            }
            catch (SimplexException ex)
            {
                MessageBox.Show(ex.Message, "Симплекс-метод", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка расчёта: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            ClearAll();
        }

        private void LoadButton_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                string text = File.ReadAllText(dialog.FileName, Encoding.UTF8);
                InputData data = ParseInputFromTxt(text);

                VariablesCountTextBox.Text = data.N.ToString(CultureInfo.InvariantCulture);
                ConstraintsCountTextBox.Text = data.M.ToString(CultureInfo.InvariantCulture);
                ProblemTypeComboBox.SelectedIndex = data.IsMaximization ? 0 : 1;

                CreateInputTable(data.N, data.M);
                FillInputTable(data);

                ResultTextBox.Text = "Данные успешно загружены.";
                FinalTableTextBox.Clear();
                _lastInputData = data;
                _lastResult = null;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (_inputTable == null)
            {
                MessageBox.Show("Нет данных для сохранения.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!TryReadInputData(out InputData inputData))
            {
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = "simplex_result.txt"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                File.WriteAllText(dialog.FileName, BuildSaveContent(inputData, _lastResult), Encoding.UTF8);
                MessageBox.Show("Файл успешно сохранён.", "Сохранение", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка сохранения: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool TryParseDimensions(out int n, out int m)
        {
            n = 0;
            m = 0;

            if (!int.TryParse(VariablesCountTextBox.Text, out n) || n <= 0)
            {
                MessageBox.Show("Введите корректное количество переменных n (> 0).", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!int.TryParse(ConstraintsCountTextBox.Text, out m) || m <= 0)
            {
                MessageBox.Show("Введите корректное количество ограничений m (> 0).", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            return true;
        }

        private void CreateInputTable(int n, int m)
        {
            _inputTable = new DataTable();
            _inputTable.Columns.Add("RowLabel", typeof(string));

            for (int j = 1; j <= n; j++)
            {
                _inputTable.Columns.Add("x" + j, typeof(string));
            }

            _inputTable.Columns.Add("Sign", typeof(string));
            _inputTable.Columns.Add("B", typeof(string));

            for (int i = 0; i < m; i++)
            {
                DataRow row = _inputTable.NewRow();
                row["RowLabel"] = "Огр. " + (i + 1);
                row["Sign"] = "<=";
                for (int j = 1; j <= n; j++)
                {
                    row["x" + j] = string.Empty;
                }
                row["B"] = string.Empty;
                _inputTable.Rows.Add(row);
            }

            DataRow objectiveRow = _inputTable.NewRow();
            objectiveRow["RowLabel"] = "Cj";
            objectiveRow["Sign"] = "-";
            for (int j = 1; j <= n; j++)
            {
                objectiveRow["x" + j] = string.Empty;
            }
            objectiveRow["B"] = "0";
            _inputTable.Rows.Add(objectiveRow);

            ConfigureInputGrid(n, m);
            InputDataGrid.ItemsSource = _inputTable.DefaultView;

            _lastResult = null;
            _lastInputData = null;
            ResultTextBox.Text = "Таблица создана. Заполните коэффициенты.";
            FinalTableTextBox.Clear();
        }

        private void ConfigureInputGrid(int n, int m)
        {
            InputDataGrid.Columns.Clear();

            DataGridTextColumn labelColumn = new DataGridTextColumn
            {
                Header = "Строка",
                Binding = new Binding("RowLabel"),
                IsReadOnly = true,
                Width = 100
            };
            InputDataGrid.Columns.Add(labelColumn);

            for (int j = 1; j <= n; j++)
            {
                InputDataGrid.Columns.Add(new DataGridTextColumn
                {
                    Header = "x" + j,
                    Binding = new Binding("x" + j),
                    Width = 80
                });
            }

            DataGridTemplateColumn signColumn = new DataGridTemplateColumn
            {
                Header = "Знак",
                Width = 80
            };

            FrameworkElementFactory signComboFactory = new FrameworkElementFactory(typeof(ComboBox));
            signComboFactory.SetValue(ComboBox.ItemsSourceProperty, new[] { "<=", ">=", "=" });
            signComboFactory.SetBinding(ComboBox.SelectedItemProperty, new Binding("Sign") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });

            DataTemplate signTemplate = new DataTemplate { VisualTree = signComboFactory };
            signColumn.CellTemplate = signTemplate;

            Style cellStyle = new Style(typeof(DataGridCell));
            DataTrigger objectiveTrigger = new DataTrigger
            {
                Binding = new Binding("RowLabel"),
                Value = "Cj"
            };
            objectiveTrigger.Setters.Add(new Setter(IsEnabledProperty, false));
            cellStyle.Triggers.Add(objectiveTrigger);
            signColumn.CellStyle = cellStyle;
            InputDataGrid.Columns.Add(signColumn);

            InputDataGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "b",
                Binding = new Binding("B"),
                Width = 90
            });
        }

        private bool TryReadInputData(out InputData inputData)
        {
            inputData = null;

            if (!TryParseDimensions(out int n, out int m))
            {
                return false;
            }

            if (_inputTable.Rows.Count != m + 1)
            {
                MessageBox.Show("Размер таблицы не соответствует n и m. Создайте таблицу заново.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            double[,] a = new double[m, n];
            double[] b = new double[m];
            double[] c = new double[n];
            string[] signs = new string[m];

            for (int i = 0; i < m; i++)
            {
                signs[i] = Convert.ToString(_inputTable.Rows[i]["Sign"]);
                if (string.IsNullOrWhiteSpace(signs[i]))
                {
                    MessageBox.Show("Заполните знак ограничения для строки " + (i + 1) + ".", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }

                for (int j = 0; j < n; j++)
                {
                    string raw = Convert.ToString(_inputTable.Rows[i]["x" + (j + 1)]);
                    if (!TryParseDouble(raw, out a[i, j]))
                    {
                        MessageBox.Show("Некорректный коэффициент в ограничении " + (i + 1) + ", x" + (j + 1) + ".", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return false;
                    }
                }

                string bRaw = Convert.ToString(_inputTable.Rows[i]["B"]);
                if (!TryParseDouble(bRaw, out b[i]))
                {
                    MessageBox.Show("Некорректный свободный член b в ограничении " + (i + 1) + ".", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }

                if (b[i] < -Eps)
                {
                    MessageBox.Show("Требование: bi >= 0. Проверьте ограничение " + (i + 1) + ".", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }

            for (int j = 0; j < n; j++)
            {
                string raw = Convert.ToString(_inputTable.Rows[m]["x" + (j + 1)]);
                if (!TryParseDouble(raw, out c[j]))
                {
                    MessageBox.Show("Некорректный коэффициент целевой функции Cj для x" + (j + 1) + ".", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }

            inputData = new InputData
            {
                N = n,
                M = m,
                A = a,
                B = b,
                C = c,
                Signs = signs,
                IsMaximization = ProblemTypeComboBox.SelectedIndex == 0
            };

            return true;
        }

        private CanonicalForm ConvertToCanonical(InputData input)
        {
            int n = input.N;
            int m = input.M;

            int slackCount = 0;
            int artificialCount = 0;
            for (int i = 0; i < m; i++)
            {
                switch (NormalizeSign(input.Signs[i]))
                {
                    case "<=":
                        slackCount++;
                        break;
                    case ">=":
                        slackCount++;
                        artificialCount++;
                        break;
                    case "=":
                        artificialCount++;
                        break;
                    default:
                        throw new SimplexException("Недопустимый знак ограничения в строке " + (i + 1) + ".");
                }
            }

            int totalVars = n + slackCount + artificialCount;
            double[,] canonicalA = new double[m, totalVars];
            double[] canonicalC = new double[totalVars];
            double[] b = (double[])input.B.Clone();
            int[] basis = new int[m];
            bool[] isArtificial = new bool[totalVars];

            for (int j = 0; j < n; j++)
            {
                canonicalC[j] = input.IsMaximization ? input.C[j] : -input.C[j];
            }

            int slackIndex = n;
            int artificialIndex = n + slackCount;

            for (int i = 0; i < m; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    canonicalA[i, j] = input.A[i, j];
                }

                string sign = NormalizeSign(input.Signs[i]);

                if (sign == "<=")
                {
                    canonicalA[i, slackIndex] = 1;
                    canonicalC[slackIndex] = 0;
                    basis[i] = slackIndex;
                    slackIndex++;
                }
                else if (sign == ">=")
                {
                    canonicalA[i, slackIndex] = -1;
                    canonicalC[slackIndex] = 0;
                    slackIndex++;

                    canonicalA[i, artificialIndex] = 1;
                    canonicalC[artificialIndex] = -BigM;
                    basis[i] = artificialIndex;
                    isArtificial[artificialIndex] = true;
                    artificialIndex++;
                }
                else
                {
                    canonicalA[i, artificialIndex] = 1;
                    canonicalC[artificialIndex] = -BigM;
                    basis[i] = artificialIndex;
                    isArtificial[artificialIndex] = true;
                    artificialIndex++;
                }
            }

            return new CanonicalForm
            {
                A = canonicalA,
                B = b,
                C = canonicalC,
                Basis = basis,
                IsArtificial = isArtificial,
                OriginalVariableCount = input.N,
                IsMaximizationOriginal = input.IsMaximization
            };
        }

        private double[,] BuildSimplexTable(CanonicalForm canonical)
        {
            int m = canonical.B.Length;
            int totalVars = canonical.C.Length;
            double[,] table = new double[m + 1, totalVars + 1];

            for (int i = 0; i < m; i++)
            {
                for (int j = 0; j < totalVars; j++)
                {
                    table[i + 1, j] = canonical.A[i, j];
                }
                table[i + 1, totalVars] = canonical.B[i];
            }

            for (int j = 0; j < totalVars; j++)
            {
                table[0, j] = -canonical.C[j];
            }
            table[0, totalVars] = 0;

            // Приводим строку оценок к текущему базису.
            for (int i = 1; i <= m; i++)
            {
                int basisVar = canonical.Basis[i - 1];
                double factor = canonical.C[basisVar];
                if (Math.Abs(factor) <= Eps)
                {
                    continue;
                }

                for (int j = 0; j <= totalVars; j++)
                {
                    table[0, j] += factor * table[i, j];
                }
            }

            return table;
        }

        private int FindPivotColumn(double[,] table)
        {
            int cols = table.GetLength(1);
            int rhsCol = cols - 1;
            int pivotCol = -1;
            double minValue = -Eps;

            for (int j = 0; j < rhsCol; j++)
            {
                double value = table[0, j];
                if (value < minValue)
                {
                    minValue = value;
                    pivotCol = j;
                }
            }

            return pivotCol;
        }

        private int FindPivotRow(double[,] table, int pivotCol)
        {
            int rows = table.GetLength(0);
            int rhsCol = table.GetLength(1) - 1;
            int pivotRow = -1;
            double minRatio = double.PositiveInfinity;

            for (int i = 1; i < rows; i++)
            {
                double a = table[i, pivotCol];
                if (a <= Eps)
                {
                    continue;
                }

                double ratio = table[i, rhsCol] / a;
                if (ratio < -Eps)
                {
                    continue;
                }

                if (ratio < minRatio - Eps)
                {
                    minRatio = ratio;
                    pivotRow = i;
                }
            }

            return pivotRow;
        }

        private void PerformIteration(double[,] table, int pivotRow, int pivotCol)
        {
            int rows = table.GetLength(0);
            int cols = table.GetLength(1);
            double pivot = table[pivotRow, pivotCol];

            if (Math.Abs(pivot) <= Eps)
            {
                throw new SimplexException("Деление на 0: опорный элемент слишком мал.");
            }

            for (int j = 0; j < cols; j++)
            {
                table[pivotRow, j] /= pivot;
            }

            for (int i = 0; i < rows; i++)
            {
                if (i == pivotRow)
                {
                    continue;
                }

                double factor = table[i, pivotCol];
                if (Math.Abs(factor) <= Eps)
                {
                    continue;
                }

                for (int j = 0; j < cols; j++)
                {
                    table[i, j] -= factor * table[pivotRow, j];
                }
            }
        }

        private Result SolveSimplex(InputData input)
        {
            CanonicalForm canonical = ConvertToCanonical(input);
            double[,] table = BuildSimplexTable(canonical);
            int[] basis = (int[])canonical.Basis.Clone();
            HashSet<string> visitedStates = new HashSet<string>();

            for (int iteration = 0; iteration < MaxIterations; iteration++)
            {
                string state = string.Join(",", basis);
                if (!visitedStates.Add(state))
                {
                    throw new SimplexException("Обнаружено зацикливание (повтор базиса).");
                }

                int pivotCol = FindPivotColumn(table);
                if (pivotCol == -1)
                {
                    break;
                }

                int pivotRow = FindPivotRow(table, pivotCol);
                if (pivotRow == -1)
                {
                    throw new SimplexException("Функция неограничена: не найдена ведущая строка.");
                }

                basis[pivotRow - 1] = pivotCol;
                PerformIteration(table, pivotRow, pivotCol);
            }

            if (FindPivotColumn(table) != -1)
            {
                throw new SimplexException("Превышено допустимое число итераций.");
            }

            ValidateArtificialVariables(table, basis, canonical);

            double[] x = new double[input.N];
            int rhsCol = table.GetLength(1) - 1;

            for (int i = 0; i < basis.Length; i++)
            {
                int varIndex = basis[i];
                if (varIndex < input.N)
                {
                    x[varIndex] = table[i + 1, rhsCol];
                }
            }

            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] < -1e-6)
                {
                    throw new SimplexException("Нарушено условие неотрицательности: x" + (i + 1) + " < 0.");
                }

                if (Math.Abs(x[i]) < Eps)
                {
                    x[i] = 0;
                }
            }

            double fValue = table[0, rhsCol];
            if (!input.IsMaximization)
            {
                fValue *= -1;
            }

            return new Result
            {
                X = x,
                F = fValue,
                FinalTable = table
            };
        }

        private void ValidateArtificialVariables(double[,] table, int[] basis, CanonicalForm canonical)
        {
            int rhsCol = table.GetLength(1) - 1;

            for (int i = 0; i < basis.Length; i++)
            {
                int varIndex = basis[i];
                if (canonical.IsArtificial[varIndex] && table[i + 1, rhsCol] > 1e-6)
                {
                    throw new SimplexException("Система ограничений несовместна: допустимое решение отсутствует.");
                }
            }
        }

        private void ShowResult(Result result, int n)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Оптимальное решение найдено.");
            sb.AppendLine("Ограничения: xj >= 0.");
            sb.AppendLine();

            for (int i = 0; i < n; i++)
            {
                sb.AppendLine("x" + (i + 1) + " = " + result.X[i].ToString("0.######", CultureInfo.InvariantCulture));
            }

            sb.AppendLine();
            sb.AppendLine("F = " + result.F.ToString("0.######", CultureInfo.InvariantCulture));
            ResultTextBox.Text = sb.ToString();
        }

        private string FormatMatrix(double[,] matrix)
        {
            int rows = matrix.GetLength(0);
            int cols = matrix.GetLength(1);
            StringBuilder sb = new StringBuilder();

            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    sb.Append(matrix[i, j].ToString("0.######", CultureInfo.InvariantCulture).PadLeft(12));
                }
                sb.AppendLine();
            }

            return sb.ToString();
        }

        private InputData ParseInputFromTxt(string content)
        {
            string[] lines = content
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToArray();

            int n = ParseHeaderInt(lines, "n=");
            int m = ParseHeaderInt(lines, "m=");
            double[] c = ParseSectionVector(lines, "C:", n);
            double[,] a = ParseSectionMatrix(lines, "A:", m, n);
            double[] b = ParseSectionVector(lines, "B:", m);

            string[] signs = ParseOptionalSigns(lines, m);

            return new InputData
            {
                N = n,
                M = m,
                A = a,
                B = b,
                C = c,
                Signs = signs,
                IsMaximization = true
            };
        }

        private int ParseHeaderInt(string[] lines, string prefix)
        {
            string line = lines.FirstOrDefault(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (line == null)
            {
                throw new SimplexException("Не найден параметр " + prefix);
            }

            string value = line.Substring(prefix.Length).Trim();
            if (!int.TryParse(value, out int result) || result <= 0)
            {
                throw new SimplexException("Некорректное значение " + prefix + value);
            }

            return result;
        }

        private double[] ParseSectionVector(string[] lines, string sectionName, int expectedCount)
        {
            int startIndex = Array.FindIndex(lines, l => l.Equals(sectionName, StringComparison.OrdinalIgnoreCase));
            if (startIndex < 0 || startIndex + 1 >= lines.Length)
            {
                throw new SimplexException("Секция " + sectionName + " не найдена.");
            }

            string[] parts = SplitBySpaces(lines[startIndex + 1]);
            if (parts.Length != expectedCount)
            {
                throw new SimplexException("Секция " + sectionName + " должна содержать " + expectedCount + " значений.");
            }

            double[] result = new double[expectedCount];
            for (int i = 0; i < expectedCount; i++)
            {
                if (!TryParseDouble(parts[i], out result[i]))
                {
                    throw new SimplexException("Некорректное число в секции " + sectionName + ": " + parts[i]);
                }
            }

            return result;
        }

        private double[,] ParseSectionMatrix(string[] lines, string sectionName, int rows, int cols)
        {
            int startIndex = Array.FindIndex(lines, l => l.Equals(sectionName, StringComparison.OrdinalIgnoreCase));
            if (startIndex < 0 || startIndex + rows >= lines.Length)
            {
                throw new SimplexException("Секция " + sectionName + " не найдена или неполная.");
            }

            double[,] matrix = new double[rows, cols];

            for (int i = 0; i < rows; i++)
            {
                string[] parts = SplitBySpaces(lines[startIndex + 1 + i]);
                if (parts.Length != cols)
                {
                    throw new SimplexException("В секции " + sectionName + " строка " + (i + 1) + " должна содержать " + cols + " значений.");
                }

                for (int j = 0; j < cols; j++)
                {
                    if (!TryParseDouble(parts[j], out matrix[i, j]))
                    {
                        throw new SimplexException("Некорректное число в матрице A: " + parts[j]);
                    }
                }
            }

            return matrix;
        }

        private string[] ParseOptionalSigns(string[] lines, int expectedCount)
        {
            int startIndex = Array.FindIndex(lines, l => l.Equals("Signs:", StringComparison.OrdinalIgnoreCase));
            if (startIndex < 0 || startIndex + 1 >= lines.Length)
            {
                return Enumerable.Repeat("<=", expectedCount).ToArray();
            }

            string[] parts = SplitBySpaces(lines[startIndex + 1]);
            if (parts.Length != expectedCount)
            {
                throw new SimplexException("Секция Signs должна содержать " + expectedCount + " значений.");
            }

            return parts.Select(NormalizeSign).ToArray();
        }

        private string[] SplitBySpaces(string input)
        {
            return input.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private bool TryParseDouble(string raw, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            raw = raw.Trim();

            return double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
                || double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private void FillInputTable(InputData data)
        {
            for (int i = 0; i < data.M; i++)
            {
                _inputTable.Rows[i]["Sign"] = data.Signs[i];
                for (int j = 0; j < data.N; j++)
                {
                    _inputTable.Rows[i]["x" + (j + 1)] = data.A[i, j].ToString("0.######", CultureInfo.InvariantCulture);
                }
                _inputTable.Rows[i]["B"] = data.B[i].ToString("0.######", CultureInfo.InvariantCulture);
            }

            for (int j = 0; j < data.N; j++)
            {
                _inputTable.Rows[data.M]["x" + (j + 1)] = data.C[j].ToString("0.######", CultureInfo.InvariantCulture);
            }
            _inputTable.Rows[data.M]["B"] = "0";
        }

        private string BuildSaveContent(InputData input, Result result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("n=" + input.N);
            sb.AppendLine("m=" + input.M);
            sb.AppendLine();
            sb.AppendLine("C:");
            sb.AppendLine(string.Join(" ", input.C.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture))));
            sb.AppendLine();
            sb.AppendLine("A:");
            for (int i = 0; i < input.M; i++)
            {
                string row = string.Join(" ", Enumerable.Range(0, input.N).Select(j => input.A[i, j].ToString("0.######", CultureInfo.InvariantCulture)));
                sb.AppendLine(row);
            }
            sb.AppendLine();
            sb.AppendLine("B:");
            sb.AppendLine(string.Join(" ", input.B.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture))));
            sb.AppendLine();

            sb.AppendLine("Signs:");
            sb.AppendLine(string.Join(" ", input.Signs));
            sb.AppendLine();

            if (result != null)
            {
                sb.AppendLine("FinalTable:");
                sb.AppendLine(FormatMatrix(result.FinalTable));
                sb.AppendLine("Solution:");
                for (int i = 0; i < result.X.Length; i++)
                {
                    sb.AppendLine("x" + (i + 1) + "=" + result.X[i].ToString("0.######", CultureInfo.InvariantCulture));
                }
                sb.AppendLine("F=" + result.F.ToString("0.######", CultureInfo.InvariantCulture));
            }
            else
            {
                sb.AppendLine("Solution:");
                sb.AppendLine("Расчёт ещё не выполнен.");
            }

            return sb.ToString();
        }

        private string NormalizeSign(string sign)
        {
            if (sign == null)
            {
                return "<=";
            }

            sign = sign.Trim();
            if (sign == "<=" || sign == "=<")
            {
                return "<=";
            }

            if (sign == ">=" || sign == "=>")
            {
                return ">=";
            }

            if (sign == "=")
            {
                return "=";
            }

            return sign;
        }

        private void ClearAll()
        {
            VariablesCountTextBox.Clear();
            ConstraintsCountTextBox.Clear();
            ProblemTypeComboBox.SelectedIndex = 0;
            ResultTextBox.Clear();
            FinalTableTextBox.Clear();
            _lastResult = null;
            _lastInputData = null;
            _inputTable = null;
            InputDataGrid.ItemsSource = null;
            InputDataGrid.Columns.Clear();
        }
    }

    public class Result
    {
        public double[] X { get; set; }
        public double F { get; set; }
        public double[,] FinalTable { get; set; }
    }

    internal class InputData
    {
        public int N { get; set; }
        public int M { get; set; }
        public double[,] A { get; set; }
        public double[] B { get; set; }
        public double[] C { get; set; }
        public string[] Signs { get; set; }
        public bool IsMaximization { get; set; }
    }

    internal class CanonicalForm
    {
        public double[,] A { get; set; }
        public double[] B { get; set; }
        public double[] C { get; set; }
        public int[] Basis { get; set; }
        public bool[] IsArtificial { get; set; }
        public int OriginalVariableCount { get; set; }
        public bool IsMaximizationOriginal { get; set; }
    }

    internal class SimplexException : Exception
    {
        public SimplexException(string message) : base(message)
        {
        }
    }
}
