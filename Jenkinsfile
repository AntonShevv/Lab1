// Лабораторная работа №10 — CI/CD.
// Pipeline: Checkout -> Restore -> Build -> Test -> Package -> Deploy.
// Jenkinsfile хранится в Git (корень репозитория) и подключается в задании
// через "Pipeline script from SCM".
//
// Требования к агенту Jenkins: в PATH доступны dotnet, git, docker, kubectl
// (и minikube, если используется Minikube).
// Команды выполняются через sh на Linux-агенте и через bat на Windows-агенте.

def runStep(String command) {
    if (isUnix()) {
        sh command
    } else {
        bat command
    }
}

pipeline {
    agent any

    options {
        timestamps()
        disableConcurrentBuilds()
        buildDiscarder(logRotator(numToKeepStr: '20'))
    }

    environment {
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        DOTNET_NOLOGO               = '1'

        // Имя образа и имя контейнера внутри Deployment из ЛР №9
        IMAGE_NAME      = 'flowershop-server'
        DEPLOYMENT_NAME = 'flowershop-server'
        CONTAINER_NAME  = 'server'

        // Уникальный тег — номер сборки Jenkins
        IMAGE_TAG = "${env.BUILD_NUMBER}"
    }

    stages {
        stage('Checkout') {
            steps {
                // Получение исходного кода из репозитория, указанного в задании
                checkout scm
                runStep 'git rev-parse --abbrev-ref HEAD'
                runStep 'git log -1 --pretty=format:"%h %an %ad %s"'
            }
        }

        stage('Restore') {
            steps {
                // Восстановление зависимостей всего решения (Server, Client, Tests)
                runStep 'dotnet restore ClientServer.sln'
            }
        }

        stage('Build') {
            steps {
                // --no-restore: зависимости уже восстановлены на этапе Restore
                runStep 'dotnet build ClientServer.sln --configuration Release --no-restore'
            }
        }

        stage('Test') {
            steps {
                // Unit-тесты Pub/Sub, консенсуса и конфигурации: сервер и БД не нужны.
                // HTTP-тесты FlowerShopTests требуют запущенного сервера и SQL Server,
                // поэтому они проверяются на этапе Deploy после развёртывания
                // (scripts/cicd-verify.*) — на новой версии приложения.
                runStep 'dotnet test Tests/Tests.csproj --configuration Release --no-build ' +
                        '--logger "trx;LogFileName=unit-tests.trx" ' +
                        '--filter "FullyQualifiedName!~FlowerShopTests"'
            }
            post {
                always {
                    // Результаты тестов сохраняются в задании Jenkins
                    junit allowEmptyResults: true, testResults: 'Tests/TestResults/*.trx'
                }
            }
        }

        stage('Package') {
            steps {
                // Dockerfile из ЛР №8, контекст сборки — корень репозитория
                runStep "docker build -f Server/Dockerfile -t ${env.IMAGE_NAME}:${env.IMAGE_TAG} ."
                runStep "docker image inspect ${env.IMAGE_NAME}:${env.IMAGE_TAG} --format \"{{.Id}} {{.Created}} {{.Size}}\""
                runStep "docker images ${env.IMAGE_NAME}"
            }
        }

        stage('Deploy') {
            steps {
                runStep 'kubectl cluster-info'
                runStep 'kubectl config current-context'

                script {
                    // Minikube не видит локальные образы Docker — загружаем образ в кластер.
                    // Docker Desktop использует тот же Docker Engine, загрузка не нужна.
                    def context = isUnix()
                        ? sh(script: 'kubectl config current-context', returnStdout: true).trim()
                        : bat(script: 'kubectl config current-context', returnStdout: true).trim()
                    if (context == 'minikube') {
                        runStep "minikube image load ${env.IMAGE_NAME}:${env.IMAGE_TAG}"
                    }
                }

                // Автоматическое обновление образа в Deployment
                runStep "kubectl set image deployment/${env.DEPLOYMENT_NAME} " +
                        "${env.CONTAINER_NAME}=${env.IMAGE_NAME}:${env.IMAGE_TAG}"

                // Ожидание завершения обновления; при ошибке этап завершается Failed
                runStep "kubectl rollout status deployment/${env.DEPLOYMENT_NAME} --timeout=180s"

                // Проверка состояния ресурсов и используемого образа
                runStep 'kubectl get deployments'
                runStep 'kubectl get pods -l app=flowershop-server'
                runStep "kubectl describe deployment ${env.DEPLOYMENT_NAME}"

                // Контрольные операции предметной области через Service
                script {
                    if (isUnix()) {
                        sh 'bash scripts/cicd-verify.sh'
                    } else {
                        bat 'powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\cicd-verify.ps1'
                    }
                }
            }
        }
    }

    post {
        success {
            echo "Pipeline успешно завершён. Развёрнут образ ${env.IMAGE_NAME}:${env.IMAGE_TAG} (сборка №${env.BUILD_NUMBER})."
        }
        failure {
            echo "Pipeline завершён с ошибкой. Развёртывание не выполнено (или откатилось) — см. Console Output."
        }
    }
}
