# 源节点 · Axiom 长期更新与发版规范

> 生效日期：2026-12-25 ｜ 适用范围：`Dunlebudore/Axiom` 全量后续版本

## 1. 四阶段更新闭环
- **Phase 0（基线与建仓）**：复核 N-1 回退口完好（二进制与归档包冻结只读）；新建独立开发分支或工作区，不直接在历史发布目录内覆写。
- **Phase 1（P0 核心变更）**：最小增量实现主题、核心服务与系统能力；严禁新增第三方 NuGet 包；严格保持 `--locked-mode` 离线还原与 `packages.lock.json` 零改动。
- **Phase 2（P1 抽屉、状态机与定向断言）**：补齐按需工具/状态机并新增对应测试套件；保持历史测试套件与单实例互斥锁不被误伤。
- **Phase 3（门禁、封包、覆盖与停审）**：
  1. `dotnet publish helper\Sensors.csproj -c Release -o app\helper --no-restore -warnaserror`（0 错 0 警）
  2. `dotnet publish src\Hub.csproj -c Release -o app --no-restore -warnaserror`（0 错 0 警）
  3. `Start-Process .\app\Hub.exe -ArgumentList "--check" -Wait -PassThru`（退出码 `0`，`CheckNonPass = 0`）
  4. 打包 `Axiom-vX.Y.Z-win-x64.zip` 与全量 `vX.Y.Z-SHA256.csv`（0 差异，无双重 `app\app`）
  5. 妥善退出目标旧实例后解压覆盖至独立隔离目录并保留 N-1 回退口
  6. 更新唯一桌面快捷方式与刷新图标缓存，复核卫生计数与校验清单后停审。

## 2. 硬性工程红线
- 取消 `--preview` 截图流程，使用逻辑/UIA/单元测试断言代替截图。
- 严禁引入 `NAudio` 或任何第三方 NuGet 包；仅允许 BCL 与现有锁文件内依赖。
- 禁止修改 `packages.lock.json` 与破坏 `--locked-mode --no-restore` 离线构建。
- 严禁探测、读写或访问非允许盘符、UNC 路径与 NTFS 备用数据流（ADS）；严格拦截重解析点（`ReparsePoint`）。
- 保留既有单实例互斥锁与历史归档校验清单不变。
- 任一异常立即停止并原样回传报错现场，禁止掩盖或跳过失败门禁。

## 3. 唯一桌面快捷方式规范
- 桌面仅保留唯一现役快捷方式：`%USERPROFILE%\Desktop\源节点.lnk`（英文版为 `Axiom.lnk`），`SHORTCUT_COUNT = 1`。
- `Description` 固定为 `源节点 (Axiom)`；`TargetPath` 与 `WorkingDirectory` 指向当前放行版本目录 `app\`；`IconLocation` 指向同目录 `sourcenode_axiom.ico,0`。
- 每次切换后调用 `SHChangeNotify` 与 `ie4uinit.exe -show` 刷新图标缓存。

## 4. N-1 回退协议
- 新版本上线前必须确认上一稳定版（N-1）隔离目录与归档包完整冻结。
- 禁止原地覆写 N-1 归档包与校验清单；发生严重缺陷时，只需停止新版本实例并将桌面快捷方式切回 N-1 的 `app\Hub.exe` 即可即时回退。

## 5. 跨版本配置兼容与安全存储
- `configVersion=1` 保持向后兼容：迁移逻辑仅追加缺失新键，不破坏既有用户偏好；对已废弃旧键静默忽略，保留真实非法值校验。
- 敏感凭据（邮箱授权码、令牌等）仅允许经本机 DPAPI（`CurrentUser`）加密存储于 `data\credentials\`，严禁明文落盘、明文写日志或读取外部工具私密文件。
