param([string]$Scenario="help")
$env:BASE="http://localhost:8088"; $env:KC="http://localhost:8080"
bash ./scripts/demo.sh $Scenario
