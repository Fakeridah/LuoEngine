# 发布文件完整性检查

`Publish.ps1 -VerifyFilesOnly -OutputDirectory <发布目录>`核对清单、文件大小、SHA-256 和必需文件。该模式不会启动发布包中的程序。结果写入 LuoEngine 的 Out/PublishEvidence 目录。

完整运行验证仍使用 `-VerifyOnly`。两种模式不能同时指定。

使用 `Tests/PublishIntegrityContract/Run.ps1 -OutputDirectory <新的目录>`运行合成测试，覆盖正常、篡改、额外文件、缺失、路径越界、重复、版本和模式冲突。测试复制发布脚本到独立临时目录，模拟文件不会被执行。

