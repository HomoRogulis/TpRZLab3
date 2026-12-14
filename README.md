# ShoppingCart · Модульне тестування

Лабораторна робота № 3 з тестування програмного забезпечення. Перевірено два контролери навчального інтернет-магазину на C# із застосуванням xUnit та Moq.

Основа роботи — [vladislavprosolov/TpRZLab3, версія ae902e2](https://github.com/vladislavprosolov/TpRZLab3/tree/ae902e27f81fd0caaeb7cc2890bf7eecc7176f60). Методи контролерів залишено у вихідному вигляді. З навчальної копії вилучено параметри підключення, платіжні ключі та початковий обліковий запис адміністратора з фіксованим паролем.

## Запуск тестів

Для відтворення результатів використано .NET SDK 6.0.428, .NET та ASP.NET Core Runtime 6.0.36. Під час першого запуску потрібен доступ до NuGet. Команду слід виконати в каталозі з файлом `ShoppingCart.sln`.

```shell
dotnet test ShoppingCart.sln
```

У Visual Studio можна відкрити `ShoppingCart.sln` та вибрати **Test → Run All Tests**. База даних, запуск вебсайту й ключі Stripe для перевірки не потрібні.

## Сценарії

| Файл | Що перевірено | Кількість |
|---|---|---:|
| [CategoryControllerTests.cs](ShoppingCart.Tests/CategoryControllerTests.cs) | Список і пошук категорій, створення, оновлення, відхилення некоректної моделі, видалення | 12 |
| [OrderControllerTests.cs](ShoppingCart.Tests/OrderControllerTests.cs) | Відбір позицій, обробка, відправлення і скасування замовлень, відмова в поверненні коштів | 11 |

Усього 23 тестові випадки, включно з прикладом отримання категорій. Кожен набір параметрів `InlineData` враховано окремо.

У тестах пошуку предикат контролера виконується на підготовлених записах. У тестах скасування [RefundClientStub](ShoppingCart.Tests/RefundClientStub.cs) підміняє клієнт Stripe у пам’яті й відновлює його після перевірки. Звернень до платіжної системи немає.

## Покриття

Для двох контролерів Coverlet зафіксував виконання 80 із 80 рядків і 8 із 8 гілок. Вимірювання стосується лише `CategoryController` і `OrderController`. Команди для відтворення на Windows після запуску тестів у конфігурації Debug наведено нижче.

```powershell
dotnet tool install --tool-path ./.tools coverlet.console --version 6.0.2
$dll = 'ShoppingCart.Tests/bin/Debug/net6.0/ShoppingCart.Tests.dll'
.\.tools\coverlet.exe $dll --target dotnet --targetargs "vstest $dll" `
    --include '[ShoppingCart.Web]*.CategoryController*' `
    --include '[ShoppingCart.Web]*.OrderController*' `
    --format cobertura --output ./TestResults/coverage.cobertura.xml
```

Два тести з назвою `UnknownId_ThrowsBeforeSaving` фіксують поточну поведінку програми. Для відсутнього замовлення відправлення й скасування завершуються винятком `NullReferenceException` до виклику `Save()`. Доцільно явно обробити відсутність запису й змінити відповідні перевірки. Виклики методів напряму не перевіряють маршрутизацію, права доступу, реальну базу даних або платіжну інтеграцію.
