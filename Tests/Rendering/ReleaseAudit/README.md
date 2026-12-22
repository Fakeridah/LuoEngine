# F5 发布回归证据

`RunRelease.py --help` 查看发布包、冻结来源和前一来源清单参数。脚本运行首关、固定机位、抗锯齿和 Deferred 检查。

发布审计结束并封存 manifest 后，可用 `VerifyEvidence.py <候选目录> <基线目录> --output <新文件>` 核对两批证据的清单哈希和画面集合。默认报告变化数量。渲染路径预期保持不变时，可加 `--require-identical`，使画面变化返回非零退出码。画面有意调整时应审阅差异及 Unity 对照，再决定是否建立新基线。

校验覆盖首关 1 张 RGBA、固定机位 6 张 PNG、抗锯齿 6 张 RGBA、Deferred 19 张 RGBA。它不证明动态画面、可见窗口或 Unity 运行时一致性。运行 `python -B TestVerifyEvidence.py` 检查完整、变化、缺失和清单不一致四种情况。
