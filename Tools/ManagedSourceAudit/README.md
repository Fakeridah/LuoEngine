# 托管程序集来源核对

工具读取 PE 与便携 PDB，不加载或执行被检查程序集。源文件核对要求 PDB 中记录的绝对路径对应 SourceRoot，SnapshotRoot 使用相同相对目录结构。

```powershell
.\Tools\ManagedSourceAudit\Run.ps1 -Assembly <程序集> -Pdb <便携PDB> -SourceRoot <源码根目录> -SnapshotRoot <快照根目录> -Subtree <相对子目录> -OutputDirectory <新的目录> -ProjectFile <快照中的项目文件>
```

ProjectFile 可省略。提供后会核对项目中显式命名的嵌入资源与程序集中的字节。工具支持显式 Include 和 LogicalName，不求值 MSBuild 条件。

源码结果覆盖 PDB 文档校验和。未出现在 PDB 中的源文件单独计数。结果不能证明编译命令、完整构建输入或运行行为。需要 .NET 8 SDK。

