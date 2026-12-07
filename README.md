# CFET2 Core

## Cfet2NoEvent

```csharp
[Cfet2Status, Cfet2NoEvent]
public string DeviceModel => "CFET2";

using var subscription = MyHub.SubscribeResource("/device/DeviceModel", OnChanged);
if (subscription.Status == ResourceSubscriptionStatus.Skipped)
    Console.WriteLine(subscription.Reason); // 不读取 InitialValue
```

`Cfet2NoEvent` 只允许与 Status/Config 资源声明组合。Config 的任一实现标记后，整个资源生效；与 `Cfet2Event` 在同一成员或同名 Config 的不同实现上同时出现，注册时抛出 `BadThingImplementaionException`，包含 Thing、资源及成员信息。

本地精确资源订阅返回 `Skipped / NoEvent`，不读 getter；`InitialValue` 为 null，Token 为未注册、可重复 Dispose 的空操作 Token。正常订阅返回 `Created`；远程 Created 仍不代表远端 ACK。远程允许先 GET 一次，再根据响应中的 `NoEvent` 跳过。旧端不提供字段时兼容原行为。

`SubscribeResources` 排除标记资源的所有事件类型，并保留逐资源跳过诊断；全部目标被禁止时返回空操作订阅。`AcquireResourceObservation`、自动观察列表和 MQTT 观察租约均返回 `Skipped`、`ResourceObservationReason.NoEvent`，没有观察句柄。自动观察白名单不能覆盖该标记。

现有 Config 的 Insert/Delete 动作本身尚未实现，本次不新增这些操作；属性汇总逻辑不限制 ConfigAction，仍由原有动作校验决定资源能否注册。

普通 `Subscribe`、`Publish`、`PublishResource` 和 Get/Set 仍可使用。`EventFilter.IsResourceSubscription` 区分资源订阅；资源订阅 API 自动设置该字段。`EventArg.NoEvent` 是源端资源元数据，不依赖 sample 或精简消息格式。通信模块使用 `SubscribeEventsWithObservation` 保留普通事件投递，同时只观察符合条件的资源。


## 资源订阅的建立与发布

`SubscribeResource` 返回 `ResourceSubscription`，通过 `InitialValue` 读取初始值，通过 `Dispose()` 取消订阅。初始 Get 失败时抛错。远程返回只表示初始 Get 与本地事件注册完成，不等待远端成功 ACK；后续失败须查看 WebSocket Pending/Active/Failed 状态、LastError 和日志。初始 Get 与订阅并非原子操作，不保证覆盖两者之间的每次变化。

符合资格的未标记资源在存在观察需求时自动观测；资源订阅、独立观察句柄和 `AutoObserveList` 常驻观察共享同一路径的任务，最后一个观察需求释放后停止。所有含参数 getter（包括默认参数和 `params`）都不自动观测。标记 `[Cfet2Event]` 的资源由 Thing 在更新后显式调用 `MyHub.PublishResource(GetPathFor(nameof(资源成员)), value)`；属性标记本身不产生事件。Config 的分离 Get/Set 方法须把标记放在 Set 方法上。

`GlobalConfig.ResourceObservationIntervalMs` 默认 500 ms，仅接受正整数；`WebSocketResubscribeIntervalMs` 默认 10 ms，接受非负整数，由 APP 传给 WebSocket 模块。缺失或非法配置使用各自默认值；观测周期须在 Hub 创建前配置。

CFET2 的核心运行时。它提供 `Hub`、Thing、资源访问、Sample、中间件、通信模块管理和事件基础设施。

## 功能

- 支持 Thing 与 Hub 的挂载、导航和资源访问。
- 提供 `Status`、`Config`、`Method` 资源模型及 get/set/invoke 请求处理。
- 通过 `CommunicationManager` 管理资源通信模块和事件通信模块。
- 支持本地与远程事件订阅分离、Host 归一化与隔离、事件路由表和并发安全订阅清理。
- 支持日志、中间件、配置和 Sample 上下文。
- 已实现本地与远程 `SubscribeResource`、`[Cfet2Event]` 原生事件标识，以及符合资格的标量和容器资源内部周期观测。远程路径通过资源模块取得初始值，再经事件模块注册订阅；WebSocket 服务端已接入精确和正则资源订阅。完整 HTTP + WebSocket 应用链路的验证范围须以实际测试记录为准。
- 已实现 `AutoObserveList` / `AutoDenyList`、公共资源快照比较、`Thing.PublishResourceIfChanged`、minDelta 阈值和 HTTP 事件订阅传输选择配置。

## 快速开始

以下命令安装 Core 3.3.1。该版本提供下文的 WS 编码、订阅级别和 MQTT 发送限额配置接口。标准宿主需搭配支持这些配置的 CFET2App 和通信模块。

```powershell
dotnet add package CFET2Core --version 3.3.1
```

最小宿主示例：

```csharp
public sealed class MyHost : CFET2Host
{
    public void Configure()
    {
        MyHub.TryAddThing(new MyThing(), "/", "myThing");
    }
}
```

## 配置与扩展

- 库目标框架为 `netstandard2.0`；测试项目使用 .NET 10。
- `EventHub.Subscribe(EventFilter, Action<EventArg>)` 是已标记 `[Obsolete]` 的本地/远程事件过滤订阅接口，不等同于资源级 `Subscribe`，也不能订阅 `status`、`config` 等资源。
- 从源码运行测试：`dotnet test .\Code\CodeTest\CodeTest.csproj`。

标准宿主启动时从 `GlobalConfig.json` 读取出站 WS 的 `encoding` 和 `PerformanceLevel`，缺省为 `"json"` 和整数 `0`。订阅显式指定的级别优先，包括显式指定 `0`。MQTT 的 `MqttEventSendMaxPayloadBytes` 是单条事件发送限额，缺省为 65,536 字节（64 KiB），接受 1 至 1,048,576 的 JSON 整数。 [配置示例与生效规则](Code/CFET2Core/doc/通信配置与路由/通信配置与HTTP事件订阅路由实现方案.md#事件编码与发送限额)

## 资源自动观测的类型边界

`Hub.SubscribeResource` 对没有 `[Cfet2Event]` 且 getter 无参数的 Status/Config 资源，支持以下标量及容器：

- `byte`、`sbyte`、`short`、`ushort`、`int`、`uint`、`long`、`ulong`、`float`、`double`、`decimal`。
- `bool`、`char`、`string`、枚举。
- `DateTime`、`DateTimeOffset`、`TimeSpan`、`Guid`，以及上述值类型的 `Nullable<T>`。
- 数组（包括多维、锯齿数组）、精确的 `List<T>` 和 `Dictionary<TKey, TValue>`。元素及字典值递归支持上述标量和这三类容器；字典键仅支持上述标量及其可空值类型。

自动观测资格按 getter 的声明类型判断；`Status<T>`、`Config<T>`、`SampleBase<T>` 及其派生类按 `T` 判断。不支持自定义类/结构体、容器子类、接口声明、其他集合，以及 `object`、非泛型 `ISample` 等无法确定受支持值类型的声明。无参数的未标记资源在精确订阅时遇到这些声明，会抛出 `WrongResourceActionException`，不建立订阅或观测任务；正则组合返回该资源的 `Skipped` 结果并保留事件订阅。即使初值为 null，也按声明类型判断；容器复制时还会校验实际类型。含参数资源不轮询，精确订阅可读取指定参数的初值并接收对应路径的主动事件，详见订阅使用文档。

需要自动观测的旧资源应返回明确的受支持标量或容器类型，或具体的泛型 Sample；其他复杂资源可标记 `[Cfet2Event]` 并由 Thing 主动发布事件。仅添加属性不会自动产生事件，直接发布的复杂对象应保持稳定，发布后不要继续原地修改同一实例。该限制不影响普通 Get/Set。

比较基线保存独立快照。标量使用 `object.Equals`；数组和 List 比较形状或长度、顺序及内容，Dictionary 按键和值内容比较并保留键比较器。容器原地内容变化可触发 changed，内容相同的新实例不重复发布；null 与非 null 的转换视为变化。数值标量可通过 `ResourceMinDelta` 和 `ResourceMinDeltaOverrides` 设置发布阈值，默认 0；与上次成功入队的基准比较，容器和非数值仍使用内容比较，浮点边界不加 epsilon。轮询不能保证捕获两次采样之间的每一次变化。资源实现应保持 Sample 的值与其声明类型一致，并自行同步容器读写。

WebSocket 服务端无参数精确资源订阅复用同一校验，不支持的自动观测通过失败 ACK 返回；正则组合按逐资源结果跳过不合格资源。远程调用仍不等待成功 ACK。

`Thing.PublishResourceIfChanged` 为主动发布提供独立快照和按路径保存的比较基准，支持参数化事件路径，并使用同一 minDelta 配置；首次调用发布，返回 true 仅表示 Core 接受入队。直接 `Publish` / `PublishResource` 不执行阈值比较，也不更新该辅助函数的基准。

`AutoObserveList` 在全部 Thing.Start 成功后建立常驻观察；`AutoDenyList` 禁止自动轮询，不屏蔽主动事件。列表、阈值和通信选择均采用启动配置快照，修改后重建 Core 或重启应用。HTTP 事件订阅通过 `HttpEventSubscriptionTransport` 选取事件模块，WebSocket 地址使用 `WebSocketPortOffset`（默认 1）。HTTP 初读仍由资源模块完成。

MQTT 配置在创建 Core 时形成不可变快照。标准宿主默认通过 WebSocket 发布和订阅事件。只有 `EventPublishTransports` 包含 `"Mqtt"`，或 `HttpEventSubscriptionTransport` 为 `"Mqtt"` 时，宿主才注册 MQTT 模块并异步连接 Broker。可单独通过 MQTT 发布，也可同时通过 WS 和 MQTT 发布。[APP 事件通信配置](../newcfet2app/CFET2APP/Config/README.md)

## 文档

### EventHub 关闭行为

`Init()` 重复调用不会创建额外事件线程。`Dispose()` 标记关闭、取消并唤醒本地/远程事件循环，等待它们退出后清理队列、等待句柄和取消对象；重复 Dispose 安全。关闭后的 Publish/远程事件输入被忽略，新的 Init/Subscribe 抛出 `ObjectDisposedException`，旧 token 可安全释放。

关闭不等待已经执行中的用户 handler，也不等待被业务阻塞的资源 getter；观测任务取消后，其取消对象在任务实际退出时释放。正常情况下 Dispose 返回时两条事件循环已结束；若循环被异常耗时的过滤或日志处理阻塞，最多等待 5 秒并告警，退出后再释放句柄。事件循环内触发关闭时也使用延迟释放，避免等待自身。关闭不保证排空待处理事件。

### 相关文档

- [订阅使用与参数边界](<Code/CFET2Core/doc/订阅使用/订阅使用设计文档.md>)
- [容器自动观察](<Code/CFET2Core/doc/自动观察引用类型/自动观察引用类型变化实现方案.md>)
- [自动观察列表](<Code/CFET2Core/doc/自动观察列表/自动观察列表实现方案.md>)
- [公共比较与主动变化发布](<Code/CFET2Core/doc/主动变化发布/公共比较与主动变化发布实现方案.md>)
- [minDelta 使用示例](<Code/CFET2Core/doc/主动变化发布/minDelta使用示例.md>)
- [通信配置与路由](<Code/CFET2Core/doc/通信配置与路由/通信配置与HTTP事件订阅路由实现方案.md>)
- [事件处理总体设计](<Doc/new doc/CFETCore事件处理总体设计.md>)
- [事件系统落地方案](<Doc/new doc/CFETCore事件系统落地方案.md>)
- [升级内容](<Doc/new doc/CFETCore升级内容.md>)
- [当前生命周期](Doc/CFETCore当前生命周期说明.md)
- [生命周期与事件出口设计](Doc/CFETCore生命周期与事件出口设计方案.md)
- [源端样本时间戳](<Doc/new doc/ISample时间戳.md>)
- [当前生命周期](Doc/CFETCore当前生命周期说明.md)
- [生命周期与事件出口设计](Doc/CFETCore生命周期与事件出口设计方案.md)
- [源端样本时间戳](<Doc/new doc/ISample时间戳.md>)
- [历史资料](<Expired/old doc/>)

## 构建与发布

在 Core 仓库根目录使用 .NET 10 SDK 执行 Release 构建和测试。

```powershell
dotnet build Code/CFET2Core/CFET2Core.csproj -c Release
dotnet test Code/CodeTest/CodeTest.csproj -c Release
```

默认分支的 GitLab `versionBuild` 任务确定包版本，执行 Release 测试和构建，并生成 `artifacts/*.nupkg`。版本递增时，CI 将项目文件中的新版本回写到默认分支。

GitLab 的 `publish` 任务调用发布脚本，把包交给共享 GitHub 发布仓库并等待结果。GitHub Actions 通过 NuGet Trusted Publishing 将包上传到 NuGet.org，发布结果回传到 GitLab 流水线。 [GitLab 流水线配置](.gitlab-ci.yml) · [发布脚本](ci/publish-via-github.sh)

| 提交标记 | 行为 |
| --- | --- |
| 缺省 | 递增补丁版本 |
| 末尾 `-b` | 递增次版本，补丁版本归零 |
| 末尾 `-a` | 递增主版本，次版本和补丁版本归零 |
| `-sameversion` | 使用项目当前版本执行构建和发布流程，省略版本回写 |
| `-notest` | 跳过测试，继续构建、打包和发布 |
| `[skip ci]` | 跳过整个流水线，适用于仅需更新文档的提交 |

先确认 Core 流水线发布成功且新包能从 NuGet.org 还原，再同步 CI 的版本回写，并将本轮需要更新的通信模块改为引用实际发布的 Core 版本。相关通信模块包可还原后，最后更新 CFET2App 的包引用。

## 许可证

本项目采用 [MIT 许可证](LICENSE)。

## 如何引用

如果您在研究中使用了 [CFET2 Core](https://github.com/jtext-103/NewCFET2Core)，请在论文中注明组件名称、版本和仓库地址，并引用以下介绍 CFET 框架的论文。

Wei Zheng, Yuxing Wang, Ming Zhang, Zhou Yang, Yuan Pan. Designing CODAC system for tokamaks using web technology. *Fusion Engineering and Design*, 146 (2019), 2379–2383. [DOI: 10.1016/j.fusengdes.2019.03.195](https://doi.org/10.1016/j.fusengdes.2019.03.195)
